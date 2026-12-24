using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Exceptions;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Organisation;
using Testcontainers.PostgreSql;
using static StatsTid.Tests.Regression.Organisation.TransferWriteTests;

namespace StatsTid.Tests.Regression.Concurrency;

/// <summary>
/// S157 TASK-15701-T: criterion 11 (every filled cell of REF's writer table, once: the real route, the repository for
/// <c>role_config_overrides</c>) and criterion 10's forced race. The rules must not stop an ordinary change. Each fact
/// reads the rows back as <c>from..to=value</c>, so it can fail on more than the status.
///
/// <para><b>Red conditions of the GUARDs.</b> A writer that closes the old row on day D and opens the new one on D is
/// refused (the request fails) if the rules use <c>[]</c> instead of <c>[)</c> (M18); a writer that stored the new row
/// before closing the old one is refused by any overlap rule; a reopened or retired empty row is refused by a rule that
/// counts it as covering. A refusal fact ("Refused ...") fails if the route's date check is removed.</para>
///
/// <para>The host's clock is Tuesday 30 June 2026. Each fact has its own person, organisation or key; seeds are plain
/// inserts (ruling 62 c). The real <c>init.sql</c> on a plain container. Docker-gated: CI-pending.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class DatedRowWriterTests : IClassFixture<DatedRowWriterTests.Backend>
{
    private static readonly DateOnly Today = new(2026, 6, 30);

    public sealed class Backend : IAsyncLifetime
    {
        private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("statstid_test").WithUsername("statstid").WithPassword("statstid_test").Build();

        private StatsTidWebApplicationFactory _factory = null!;

        public string Cs => _container.GetConnectionString();

        public WebApplicationFactory<Program> Host { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            await _container.StartAsync();
            await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(Cs);
            _factory = new StatsTidWebApplicationFactory(Cs, withoutLeaverJob: true);
            Host = _factory.WithFixedToday(Today);
            _ = Host.CreateClient(); // boots the seeders before any fact seeds (PAT-008)
        }

        public async Task DisposeAsync()
        {
            Host?.Dispose();
            _factory?.Dispose();
            await _container.DisposeAsync();
        }
    }

    private readonly Backend _fx;
    private readonly HttpClient _client;

    public DatedRowWriterTests(Backend fx)
    {
        _fx = fx;
        _client = GlobalAdminClient(fx.Host, "ADMIN_S157_WRITERS");
    }

    private string Cs => _fx.Cs;

    // ═══ Criterion 10: the race on a first create ════════════════════════════

    /// <summary>
    /// Two first creates of one entitlement config: both pass the "no open row" check, then both wait at the insert on a
    /// lock the test holds; released, one is created and the other gets the route's own 412.
    /// <b>Red conditions (GUARD).</b> If the overlap rule answered before the unique index (created before it in
    /// <c>init.sql</c>), the loser would get 23P01 and the answer would be 500 or the shared 409, not 412.
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task RaceOnAFirstCreate_TheLoserGetsTheRoutesOwn412()
    {
        var code = NewKey();
        await using var holder = new NpgsqlConnection(Cs);
        await holder.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await using (var lockCmd = new NpgsqlCommand("LOCK TABLE entitlement_configs IN SHARE MODE", holder, tx))
            await lockCmd.ExecuteNonQueryAsync();

        var first = PostEntitlementAsync(code, 3m);
        var second = PostEntitlementAsync(code, 4m);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await ScalarLongAsync(Cs,
                   "SELECT COUNT(*) FROM pg_locks WHERE relation = 'entitlement_configs'::regclass AND NOT granted") < 2)
        {
            Assert.True(DateTime.UtcNow < deadline && !first.IsCompleted && !second.IsCompleted,
                "the two creates did not both reach the insert and wait on the held lock");
            await Task.Delay(50);
        }
        await tx.CommitAsync();

        using var a = await first;
        using var b = await second;
        Assert.Equal(
            new[] { HttpStatusCode.Created, HttpStatusCode.PreconditionFailed },
            new[] { a.StatusCode, b.StatusCode }.Order().ToArray());
        var loser = a.StatusCode == HttpStatusCode.Created ? b : a;
        Assert.Contains("created concurrently", await loser.Content.ReadAsStringAsync());
        Assert.Equal(1L, await ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM entitlement_configs WHERE agreement_code = @k", ("k", code)));
    }

    // ═══ employee_profiles ═══════════════════════════════════════════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Profile_SameDayChange_IsMadeInPlace()
    {
        var person = await SeedAsync();
        await PutProfileAsync(person, Today, 0.8m);

        await PutProfileAsync(person, Today, 0.6m);

        Assert.Equal("0001-01-01..2026-06-30=1.000 2026-06-30..=0.600", await ProfileRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Profile_Backdated_ClosesTheOldRowFirst()
    {
        var person = await SeedAsync();

        await PutProfileAsync(person, new DateOnly(2026, 3, 2), 0.8m);

        Assert.Equal("0001-01-01..2026-03-02=1.000 2026-03-02..=0.800", await ProfileRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Profile_BackdatedIntoAGap_RunsUpToTheNextRow()
    {
        var person = await SeedAsync();
        await ExecAsync(
            "UPDATE employee_profiles SET effective_to = '2026-01-01' WHERE employee_id = @p", ("p", person));
        await ExecAsync(
            """
            INSERT INTO employee_profiles (employee_id, part_time_fraction, effective_from, employment_category)
            VALUES (@p, 1.000, '2026-04-01', 'Standard')
            """, ("p", person));

        await PutProfileAsync(person, new DateOnly(2026, 2, 2), 0.8m);

        Assert.Equal("0001-01-01..2026-01-01=1.000 2026-02-02..2026-04-01=0.800 2026-04-01..=1.000",
            await ProfileRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Profile_Scheduled_ClosesTheOldRowFirst()
    {
        var person = await SeedAsync();

        await PutProfileAsync(person, new DateOnly(2026, 8, 3), 0.8m);

        Assert.Equal("0001-01-01..2026-08-03=1.000 2026-08-03..=0.800", await ProfileRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Profile_Cancelled_EndsTodaysRowToday_AndTheScheduledOneOnItsOwnStart()
    {
        var person = await SeedAsync();
        await PutProfileAsync(person, new DateOnly(2026, 8, 3), 0.8m);

        await DeleteProfileAsync(person);

        Assert.Equal("0001-01-01..2026-06-30=1.000 2026-08-03..2026-08-03=0.800", await ProfileRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Profile_PutBackAfterACancel_StartsWhereTheOldOneEnded()
    {
        var person = await SeedAsync();
        await DeleteProfileAsync(person);
        var req = JsonRequest(HttpMethod.Put, $"/api/admin/employee-profiles/{person}",
            new { effectiveFrom = "2026-06-30", partTimeFraction = 0.6m }, ifNoneMatch: true);

        await SendOkAsync(req, HttpStatusCode.OK, "the re-create");

        Assert.Equal("0001-01-01..2026-06-30=1.000 2026-06-30..=0.600", await ProfileRowsAsync(person));
    }

    /// <summary>A profile put back today, after a cancel that retired a scheduled change, holds on every day from
    /// today on, the scheduled day and past it included (QUAL-268). <b>Red conditions (GUARD).</b> A put-back that
    /// stops at the retired row (no second write reopening it in the profile PUT) gives 2026-08-03 as the first day
    /// without a profile.</summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Profile_PutBackAfterACancelledScheduledChange_HoldsOnEveryDayFromToday()
    {
        var person = await SeedAsync();
        await PutProfileAsync(person, new DateOnly(2026, 8, 3), 0.8m);
        await DeleteProfileAsync(person);
        var req = JsonRequest(HttpMethod.Put, $"/api/admin/employee-profiles/{person}",
            new { effectiveFrom = "2026-06-30", partTimeFraction = 0.6m }, ifNoneMatch: true);

        await SendOkAsync(req, HttpStatusCode.OK, "the re-create");

        // The first day without a profile is today or some row's end; empty means there is none.
        var firstUncovered = await ScalarStringAsync(
            """
            SELECT COALESCE(to_char(min(d.day), 'YYYY-MM-DD'), '')
            FROM (SELECT DATE '2026-06-30' AS day
                  UNION SELECT effective_to FROM employee_profiles
                        WHERE employee_id = @k AND effective_to >= DATE '2026-06-30') d
            WHERE NOT EXISTS (SELECT 1 FROM employee_profiles p WHERE p.employee_id = @k
                              AND p.effective_from <= d.day AND (p.effective_to IS NULL OR p.effective_to > d.day))
            """, person);
        Assert.True(firstUncovered == "",
            $"no profile on {firstUncovered}; rows: {await ProfileRowsAsync(person)}");
        Assert.Equal("0.600", await ScalarStringAsync(
            """
            SELECT string_agg(DISTINCT part_time_fraction::text, ' ') FROM employee_profiles
            WHERE employee_id = @k AND effective_from >= DATE '2026-06-30'
              AND effective_to IS DISTINCT FROM effective_from
            """, person));
    }

    // ═══ user_agreement_codes ════════════════════════════════════════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task AgreementCode_SameDayChange_IsMadeInPlace()
    {
        var person = await SeedAsync();
        await PutCodeAsync(person, "HK", Today);

        await PutCodeAsync(person, "PROSA", Today);

        Assert.Equal("0001-01-01..2026-06-30=AC 2026-06-30..=PROSA", await CodeRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task AgreementCode_Backdated_ClosesTheOldRowFirst()
    {
        var person = await SeedAsync();

        await PutCodeAsync(person, "HK", new DateOnly(2026, 3, 2));

        Assert.Equal("0001-01-01..2026-03-02=AC 2026-03-02..=HK", await CodeRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task AgreementCode_BackdatedIntoAGap_RunsUpToTheNextRow()
    {
        var person = await SeedAsync();
        await ExecAsync(
            "UPDATE user_agreement_codes SET effective_to = '2026-01-01' WHERE user_id = @p", ("p", person));
        await ExecAsync(
            """
            INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from)
            VALUES (gen_random_uuid(), @p, 'AC', '2026-04-01')
            """, ("p", person));

        await PutCodeAsync(person, "HK", new DateOnly(2026, 2, 2));

        Assert.Equal("0001-01-01..2026-01-01=AC 2026-02-02..2026-04-01=HK 2026-04-01..=AC", await CodeRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task AgreementCode_Scheduled_ClosesTheOldRowFirst()
    {
        var person = await SeedAsync();

        await PutCodeAsync(person, "HK", new DateOnly(2026, 8, 3));

        Assert.Equal("0001-01-01..2026-08-03=AC 2026-08-03..=HK", await CodeRowsAsync(person));
    }

    // ═══ user_organisations ══════════════════════════════════════════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Organisation_Move_ClosesFirst_AndASecondMoveTheSameDayIsMadeInPlace()
    {
        var person = await SeedAsync();
        using (var move = await PutUserAsync(_client, Cs, person, new { primaryOrgId = "STY02" }))
            await AssertStatusAsync(move, HttpStatusCode.OK, "the move");
        Assert.Equal("0001-01-01..2026-06-30=STY01 2026-06-30..=STY02", await OrganisationRowsAsync(person));

        using var again = await PutUserAsync(_client, Cs, person, new { primaryOrgId = "STY04" });
        await AssertStatusAsync(again, HttpStatusCode.OK, "the second move the same day");

        Assert.Equal("0001-01-01..2026-06-30=STY01 2026-06-30..=STY04", await OrganisationRowsAsync(person));
    }

    /// <summary>Before the open row's start: refused. A future date: refused (scheduled moves are not possible).</summary>
    [Theory]
    [InlineData("2026-06-29", "BEFORE_CURRENT_ORGANISATION")]
    [InlineData("2026-07-01", "EFFECTIVE_FROM_NOT_TODAY_OR_PAST")]
    [Trait("S157", "GUARD")]
    public async Task Organisation_MoveOnARefusedDate_WritesNothing(string date, string code)
    {
        var person = await SeedAsync();
        using (var move = await PutUserAsync(_client, Cs, person, new { primaryOrgId = "STY02" }))
            await AssertStatusAsync(move, HttpStatusCode.OK, "set-up: the move today");

        using var refused = await PutUserAsync(_client, Cs, person, new { primaryOrgId = "STY04", effectiveFrom = date });

        await AssertStatusAsync(refused, HttpStatusCode.BadRequest, "a move on " + date);
        await TransferWriteTests.AssertDateRefusalAsync(refused, code, "2026-06-30");
        Assert.Equal("0001-01-01..2026-06-30=STY01 2026-06-30..=STY02", await OrganisationRowsAsync(person));
    }

    // ═══ local_agreement_profiles ════════════════════════════════════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task LocalProfile_SameDaySave_IsMadeInPlace()
    {
        var org = await NewOrgAsync();
        await PutLocalAsync(org, Today, 10m, ifMatch: null, HttpStatusCode.OK);

        await PutLocalAsync(org, Today, 20m, ifMatch: 1, HttpStatusCode.OK);

        Assert.Equal("2026-06-30..=20.00", await LocalRowsAsync(org));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task LocalProfile_LaterDate_ClosesTheOldRowFirst()
    {
        var org = await NewOrgAsync();
        await PutLocalAsync(org, new DateOnly(2026, 3, 2), 10m, ifMatch: null, HttpStatusCode.OK);

        await PutLocalAsync(org, new DateOnly(2026, 6, 1), 20m, ifMatch: 1, HttpStatusCode.OK);

        Assert.Equal("2026-03-02..2026-06-01=10.00 2026-06-01..=20.00", await LocalRowsAsync(org));
    }

    /// <summary>Before the current profile's start: refused. A future date: refused (scheduling is not possible).</summary>
    [Theory]
    [InlineData("2026-03-02")]
    [InlineData("2026-07-06")]
    [Trait("S157", "GUARD")]
    public async Task LocalProfile_RefusedDate_WritesNothing(string date)
    {
        var org = await NewOrgAsync();
        await PutLocalAsync(org, new DateOnly(2026, 6, 1), 10m, ifMatch: null, HttpStatusCode.OK);

        await PutLocalAsync(org, DateOnly.ParseExact(date, "yyyy-MM-dd"), 20m, ifMatch: 1, HttpStatusCode.BadRequest);

        Assert.Equal("2026-06-01..=10.00", await LocalRowsAsync(org));
    }

    // ═══ wage_type_mappings ══════════════════════════════════════════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task WageType_SameDayEdit_IsMadeInPlace()
    {
        var type = NewKey();
        await PostWageAsync(type, "SLS_A", Today, HttpStatusCode.Created);

        await PutWageAsync(type, "SLS_B", ifMatch: 1);

        Assert.Equal("2026-06-30..=SLS_B", await WageRowsAsync(type));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task WageType_EditOfAnEarlierRow_ClosesItFirst()
    {
        var type = NewKey();
        await SeedWageAsync(type, "SLS_A", new DateOnly(2025, 1, 1), null);

        await PutWageAsync(type, "SLS_B", ifMatch: 1);

        Assert.Equal("2025-01-01..2026-06-30=SLS_A 2026-06-30..=SLS_B", await WageRowsAsync(type));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task WageType_Backdating_FillsOnlyUncoveredDays()
    {
        var type = NewKey();
        await SeedWageAsync(type, "SLS_A", new DateOnly(2025, 1, 1), new DateOnly(2025, 3, 1));
        await SeedWageAsync(type, "SLS_A", new DateOnly(2025, 6, 1), null);

        await GapFillAsync(type, new DateOnly(2025, 3, 1), new DateOnly(2025, 6, 1), HttpStatusCode.Created);
        await GapFillAsync(type, new DateOnly(2025, 2, 1), new DateOnly(2025, 4, 1), HttpStatusCode.Conflict);

        Assert.Equal("2025-01-01..2025-03-01=SLS_A 2025-03-01..2025-06-01=SLS_B 2025-06-01..=SLS_A",
            await WageRowsAsync(type));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task WageType_Scheduled_IsNotPossible()
    {
        var type = NewKey();

        await PostWageAsync(type, "SLS_A", Today.AddDays(1), HttpStatusCode.UnprocessableEntity);

        Assert.Equal("", await WageRowsAsync(type));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task WageType_DeleteAndPutBackTheSameDay_ReopensTheEmptyRow()
    {
        var type = NewKey();
        await PostWageAsync(type, "SLS_A", Today, HttpStatusCode.Created);
        await DeleteWageAsync(type, ifMatch: 1);
        Assert.Equal("2026-06-30..2026-06-30=SLS_A", await WageRowsAsync(type));

        await PostWageAsync(type, "SLS_B", Today, HttpStatusCode.Created);

        Assert.Equal("2026-06-30..=SLS_B", await WageRowsAsync(type));
    }

    // ═══ entitlement_configs ═════════════════════════════════════════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Entitlement_SameDayEdit_IsMadeInPlace()
    {
        var code = NewKey();
        using (var created = await PostEntitlementAsync(code, 3m))
            await AssertStatusAsync(created, HttpStatusCode.Created, "set-up: the create");

        await PutEntitlementAsync(code, 4m, ifMatch: 1, HttpStatusCode.OK);

        Assert.Equal("2026-06-30..=4", await EntitlementRowsAsync(code));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Entitlement_EditOfAnEarlierRow_ClosesItFirst()
    {
        var code = NewKey();
        await SeedEntitlementAsync(code, new DateOnly(2025, 1, 1));

        await PutEntitlementAsync(code, 4m, ifMatch: 1, HttpStatusCode.OK);

        Assert.Equal("2025-01-01..2026-06-30=2 2026-06-30..=4", await EntitlementRowsAsync(code));
    }

    /// <summary>Backdating is refused; a future row cannot be made.</summary>
    [Theory]
    [InlineData("2026-06-29")]
    [InlineData("2026-07-01")]
    [Trait("S157", "GUARD")]
    public async Task Entitlement_EditOnAnotherDayThanToday_IsRefused(string date)
    {
        var code = NewKey();
        await SeedEntitlementAsync(code, new DateOnly(2025, 1, 1));

        await PutEntitlementAsync(code, 4m, ifMatch: 1, HttpStatusCode.UnprocessableEntity, date);

        Assert.Equal("2025-01-01..=2", await EntitlementRowsAsync(code));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Entitlement_Delete_EndsTheRowToday_AndANewOneMayStartToday()
    {
        var code = NewKey();
        await SeedEntitlementAsync(code, new DateOnly(2025, 1, 1));
        await DeleteEntitlementAsync(code, ifMatch: 1);
        Assert.Equal("2025-01-01..2026-06-30=2", await EntitlementRowsAsync(code));

        using var created = await PostEntitlementAsync(code, 5m);
        await AssertStatusAsync(created, HttpStatusCode.Created, "the create after deleting an earlier row");

        Assert.Equal("2025-01-01..2026-06-30=2 2026-06-30..=5", await EntitlementRowsAsync(code));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Entitlement_CreateAfterASameDayDelete_StaysRefused()
    {
        var code = NewKey();
        using (var created = await PostEntitlementAsync(code, 3m))
            await AssertStatusAsync(created, HttpStatusCode.Created, "set-up: the create");
        await DeleteEntitlementAsync(code, ifMatch: 1);

        using var again = await PostEntitlementAsync(code, 5m);

        await AssertStatusAsync(again, HttpStatusCode.PreconditionFailed, "the create the same day after the delete");
        Assert.Equal("2026-06-30..2026-06-30=3", await EntitlementRowsAsync(code));
    }

    // ═══ role_config_overrides (no program uses the repository) ══════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task RoleOverride_SameDay_IsUpdatedInPlace()
    {
        var category = NewKey();
        await SaveOverrideAsync(category, "CONTRACTUAL", new DateOnly(2026, 1, 1));

        var second = await SaveOverrideAsync(category, "NONE", new DateOnly(2026, 1, 1));

        Assert.Equal(SaveOutcome.UpdatedInPlace, second.Outcome);
        Assert.Equal("2026-01-01..=NONE", await OverrideRowsAsync(category));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task RoleOverride_Scheduled_ClosesTheOldRowFirst()
    {
        var category = NewKey();
        await SaveOverrideAsync(category, "CONTRACTUAL", new DateOnly(2026, 1, 1));

        var second = await SaveOverrideAsync(category, "NONE", new DateOnly(2026, 9, 1));

        Assert.Equal(SaveOutcome.Superseded, second.Outcome);
        Assert.Equal("2026-01-01..2026-09-01=CONTRACTUAL 2026-09-01..=NONE", await OverrideRowsAsync(category));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task RoleOverride_Backdated_IsRefused()
    {
        var category = NewKey();
        await SaveOverrideAsync(category, "CONTRACTUAL", new DateOnly(2026, 1, 1));

        await Assert.ThrowsAsync<InvalidProfileSupersessionException>(
            () => SaveOverrideAsync(category, "NONE", new DateOnly(2025, 1, 1)));

        Assert.Equal("2026-01-01..=CONTRACTUAL", await OverrideRowsAsync(category));
    }

    // ═══ employee_entitlement_eligibility ════════════════════════════════════
    // Backdating and scheduling have no cell to drive: the route takes no date and stamps today.

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Eligibility_SameDayToggle_IsMadeInPlace()
    {
        var person = await SeedAsync();
        await PutEligibilityAsync(person, true, ifMatch: null);

        await PutEligibilityAsync(person, false, ifMatch: 1);

        Assert.Equal("2026-06-30..=false", await EligibilityRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Eligibility_ToggleOfAnEarlierRow_ClosesItFirst()
    {
        var person = await SeedAsync();
        await ExecAsync(
            """
            INSERT INTO employee_entitlement_eligibility (employee_id, entitlement_type, eligible, effective_from)
            VALUES (@p, 'CHILD_SICK', TRUE, '2025-01-01')
            """, ("p", person));

        await PutEligibilityAsync(person, false, ifMatch: 1);

        Assert.Equal("2025-01-01..2026-06-30=true 2026-06-30..=false", await EligibilityRowsAsync(person));
    }

    // ═══ employee_hr_facts ═══════════════════════════════════════════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task HrFacts_SameDaySave_IsMadeInPlace()
    {
        var person = await SeedAsync();
        await PutFactsAsync(person, Today, true, ifMatch: null, HttpStatusCode.OK);

        await PutFactsAsync(person, Today, false, ifMatch: 1, HttpStatusCode.OK);

        Assert.Equal("2026-06-30..=false", await FactsRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task HrFacts_Scheduled_ClosesTheOldRowFirst()
    {
        var person = await SeedAsync();
        await PutFactsAsync(person, new DateOnly(2026, 3, 2), true, ifMatch: null, HttpStatusCode.OK);

        await PutFactsAsync(person, new DateOnly(2026, 7, 1), false, ifMatch: 1, HttpStatusCode.OK);

        Assert.Equal("2026-03-02..2026-07-01=true 2026-07-01..=false", await FactsRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task HrFacts_BeforeTheOpenRow_IsRefused()
    {
        var person = await SeedAsync();
        await PutFactsAsync(person, new DateOnly(2026, 6, 1), true, ifMatch: null, HttpStatusCode.OK);

        await PutFactsAsync(person, new DateOnly(2026, 3, 2), false, ifMatch: 1, HttpStatusCode.BadRequest);

        Assert.Equal("2026-06-01..=true", await FactsRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task HrFacts_Void_ReopensTheRowBefore()
    {
        var person = await SeedAsync();
        await PutFactsAsync(person, new DateOnly(2026, 3, 2), true, ifMatch: null, HttpStatusCode.OK);
        await PutFactsAsync(person, new DateOnly(2026, 7, 1), false, ifMatch: 1, HttpStatusCode.OK);
        var scheduled = await OpenFactsIdAsync(person);

        await SendOkAsync(
            JsonRequest(HttpMethod.Post, $"/api/admin/employees/{person}/hr-facts/{scheduled}/void", null, ifMatch: 2),
            HttpStatusCode.NoContent, "the void");

        Assert.Equal("2026-03-02..=true", await FactsRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task HrFacts_Replace_VoidsClosesAndInserts()
    {
        var person = await SeedAsync();
        await PutFactsAsync(person, new DateOnly(2026, 3, 2), true, ifMatch: null, HttpStatusCode.OK);
        await PutFactsAsync(person, new DateOnly(2026, 7, 1), false, ifMatch: 1, HttpStatusCode.OK);
        var scheduled = await OpenFactsIdAsync(person);

        await SendOkAsync(
            JsonRequest(HttpMethod.Post, $"/api/admin/employees/{person}/hr-facts/{scheduled}/replace",
                new { effectiveFrom = "2026-08-03", onFlexScheme = false }, ifMatch: 2),
            HttpStatusCode.OK, "the replace");

        Assert.Equal("2026-03-02..2026-08-03=true 2026-08-03..=false", await FactsRowsAsync(person));
    }

    // ═══ customary_days ══════════════════════════════════════════════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Customary_SecondRowForTheSameDay_IsRefused_ButOneForAnAgreementIsNot()
    {
        var org = await NewOrgAsync();
        await PostCustomAsync(org, Custom("2026-08-03", "2026-01-01"), HttpStatusCode.Created);

        await PostCustomAsync(org, Custom("2026-08-03", "2026-02-02"), HttpStatusCode.Conflict);
        await PostCustomAsync(org, Custom("2026-08-03", "2026-02-02", "HK"), HttpStatusCode.Created);

        Assert.Equal("2026-01-01..= 2026-02-02..=HK", await CustomRowsAsync(org));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Customary_NotYetStarted_IsCheckedTheSameWay()
    {
        var org = await NewOrgAsync();
        await PostCustomAsync(org, Custom("2026-12-01", "2026-09-01"), HttpStatusCode.Created);

        await PostCustomAsync(org, Custom("2026-12-01", "2026-10-01"), HttpStatusCode.Conflict);

        Assert.Equal("2026-09-01..=", await CustomRowsAsync(org));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Customary_Reinstate_AddsANewRowFromTheDayTheOldOneEnded()
    {
        var org = await NewOrgAsync();
        var id = await PostCustomAsync(org, Custom("2026-08-03", "2026-01-01"), HttpStatusCode.Created);
        await SendOkAsync(
            JsonRequest(HttpMethod.Post, $"/api/config/{org}/customary-days/{id}/withdraw", new { validTo = "2026-07-01" }),
            HttpStatusCode.OK, "the withdraw");

        await SendOkAsync(
            JsonRequest(HttpMethod.Post, $"/api/config/{org}/customary-days/{id}/reinstate", new { validFrom = "2026-07-01" }),
            HttpStatusCode.Created, "the reinstate");

        Assert.Equal("2026-01-01..2026-07-01= 2026-07-01..=", await CustomRowsAsync(org));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Customary_Voided_BlocksNothing()
    {
        var org = await NewOrgAsync();
        object yearly = new
        {
            recurringMonth = 5, recurringDay = 4, kind = "PAID_DAY_OFF", part = "WHOLE_DAY",
            paidMode = "GIVEN_TO_ALL", validFrom = "2026-07-01",
        };
        var id = await PostCustomAsync(org, yearly, HttpStatusCode.Created);
        await SendOkAsync(
            JsonRequest(HttpMethod.Post, $"/api/config/{org}/customary-days/{id}/void", null), HttpStatusCode.OK, "the void");

        await PostCustomAsync(org, yearly, HttpStatusCode.Created);

        Assert.Equal("2026-07-01..=", await CustomRowsAsync(org));
    }

    // ═══ reporting_lines ═════════════════════════════════════════════════════

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Line_SameDayReassign_EndsTheOldOneOnItsOwnStart()
    {
        var (person, first, second) = (await SeedAsync(), await SeedAsync(), await SeedAsync());
        await AssignAsync(person, first, Today, ifMatch: null, HttpStatusCode.Created);

        await AssignAsync(person, second, Today, ifMatch: 1, HttpStatusCode.OK);

        Assert.Equal($"2026-06-30..2026-06-30={first} 2026-06-30..={second}", await LineRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Line_LaterReassign_ClosesTheOldOneFirst()
    {
        var (person, first, second) = (await SeedAsync(), await SeedAsync(), await SeedAsync());
        await AssignAsync(person, first, new DateOnly(2026, 1, 5), ifMatch: null, HttpStatusCode.Created);

        await AssignAsync(person, second, new DateOnly(2026, 6, 1), ifMatch: 1, HttpStatusCode.OK);

        Assert.Equal($"2026-01-05..2026-06-01={first} 2026-06-01..={second}", await LineRowsAsync(person));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Line_BeforeTheCurrentLinesStart_IsRefused()
    {
        var (person, first, second) = (await SeedAsync(), await SeedAsync(), await SeedAsync());
        await AssignAsync(person, first, new DateOnly(2026, 6, 1), ifMatch: null, HttpStatusCode.Created);

        await AssignAsync(person, second, new DateOnly(2026, 5, 1), ifMatch: 1, HttpStatusCode.BadRequest);

        Assert.Equal($"2026-06-01..={first}", await LineRowsAsync(person));
    }

    /// <summary>Removing a line that has not started succeeds and leaves no open line. The end date it is given is
    /// criterion 14/15. <b>Red conditions.</b> A route that stores an end before the start is refused by
    /// <c>reporting_lines_end_not_before_start</c>, and the remove does not succeed.</summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Line_ScheduledThenRemoved_Succeeds()
    {
        var (person, manager) = (await SeedAsync(), await SeedAsync());
        await AssignAsync(person, manager, new DateOnly(2026, 8, 3), ifMatch: null, HttpStatusCode.Created);

        await RemoveLineAsync(person, ifMatch: 1);

        Assert.Equal(0L, await ScalarLongAsync(Cs,
            "SELECT COUNT(*) FROM reporting_lines WHERE employee_id = @p AND effective_to IS NULL", ("p", person)));
    }

    [Fact]
    [Trait("S157", "GUARD")]
    public async Task Line_RemovedThenAssignedAgain_IsANewLine()
    {
        var (person, first, second) = (await SeedAsync(), await SeedAsync(), await SeedAsync());
        await AssignAsync(person, first, new DateOnly(2026, 1, 5), ifMatch: null, HttpStatusCode.Created);
        await RemoveLineAsync(person, ifMatch: 1);

        await AssignAsync(person, second, Today, ifMatch: null, HttpStatusCode.Created);

        Assert.Equal($"2026-01-05..2026-06-30={first} 2026-06-30..={second}", await LineRowsAsync(person));
    }

    // ═══ Requests ════════════════════════════════════════════════════════════

    private static HttpRequestMessage JsonRequest(
        HttpMethod method, string url, object? body, long? ifMatch = null, bool ifNoneMatch = false)
    {
        var req = new HttpRequestMessage(method, url);
        if (body is not null)
            req.Content = JsonContent.Create(body);
        if (ifMatch is { } version)
            req.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        if (ifNoneMatch)
            req.Headers.TryAddWithoutValidation("If-None-Match", "*");
        return req;
    }

    private static async Task AssertStatusAsync(HttpResponseMessage rsp, HttpStatusCode expected, string what) =>
        Assert.True(rsp.StatusCode == expected,
            $"{what}: expected {(int)expected}, got {(int)rsp.StatusCode}: {await rsp.Content.ReadAsStringAsync()}");

    private async Task SendOkAsync(HttpRequestMessage request, HttpStatusCode expected, string what)
    {
        using var rsp = await _client.SendAsync(request);
        await AssertStatusAsync(rsp, expected, what);
    }

    private async Task<long> ProfileEtagAsync(string person)
    {
        using var rsp = await _client.GetAsync($"/api/admin/employee-profiles/{person}");
        await AssertStatusAsync(rsp, HttpStatusCode.OK, "the profile read");
        return long.Parse(rsp.Headers.ETag!.Tag.Trim('"'), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task PutProfileAsync(string person, DateOnly from, decimal fraction) =>
        await SendOkAsync(
            JsonRequest(HttpMethod.Put, $"/api/admin/employee-profiles/{person}",
                new { effectiveFrom = Iso(from), partTimeFraction = fraction }, ifMatch: await ProfileEtagAsync(person)),
            HttpStatusCode.OK, $"the profile PUT from {Iso(from)}");

    private async Task DeleteProfileAsync(string person) =>
        await SendOkAsync(
            JsonRequest(HttpMethod.Delete, $"/api/admin/employee-profiles/{person}", null, ifMatch: await ProfileEtagAsync(person)),
            HttpStatusCode.NoContent, "the profile close");

    private async Task PutCodeAsync(string person, string code, DateOnly from) =>
        await SendOkAsync(
            JsonRequest(HttpMethod.Put, $"/api/admin/users/{person}/agreement-code",
                new { agreementCode = code, effectiveFrom = Iso(from) },
                ifMatch: await ScalarLongAsync(Cs, "SELECT version FROM users WHERE user_id = @u", ("u", person))),
            HttpStatusCode.OK, $"the agreement-code PUT from {Iso(from)}");

    private Task PutLocalAsync(string org, DateOnly from, decimal maxOvertime, long? ifMatch, HttpStatusCode expected) =>
        SendOkAsync(
            JsonRequest(HttpMethod.Put, $"/api/config/{org}/profile/HK/OK24",
                new { effectiveFrom = Iso(from), maxOvertimeHoursPerPeriod = maxOvertime }, ifMatch, ifNoneMatch: ifMatch is null),
            expected, $"the local profile PUT from {Iso(from)}");

    private static object WageBody(string type, string wageType, DateOnly from) => new
    {
        timeType = type, wageType, okVersion = "OK24", agreementCode = "AC", position = "", effectiveFrom = Iso(from),
    };

    private Task PostWageAsync(string type, string wageType, DateOnly from, HttpStatusCode expected) =>
        SendOkAsync(JsonRequest(HttpMethod.Post, "/api/admin/wage-type-mappings", WageBody(type, wageType, from)),
            expected, "the wage-type create");

    private Task PutWageAsync(string type, string wageType, long ifMatch) =>
        SendOkAsync(JsonRequest(HttpMethod.Put, "/api/admin/wage-type-mappings", WageBody(type, wageType, Today), ifMatch),
            HttpStatusCode.OK, "the wage-type edit");

    private Task DeleteWageAsync(string type, long ifMatch) =>
        SendOkAsync(
            JsonRequest(HttpMethod.Delete,
                $"/api/admin/wage-type-mappings?timeType={type}&okVersion=OK24&agreementCode=AC&position=", null, ifMatch),
            HttpStatusCode.NoContent, "the wage-type delete");

    private Task GapFillAsync(string type, DateOnly from, DateOnly to, HttpStatusCode expected) =>
        SendOkAsync(
            JsonRequest(HttpMethod.Post, "/api/admin/wage-type-mappings/gap-fills",
                new
                {
                    timeType = type, wageType = "SLS_B", okVersion = "OK24", agreementCode = "AC", position = "",
                    effectiveFrom = Iso(from), effectiveTo = Iso(to),
                }),
            expected, $"the gap fill from {Iso(from)}");

    private static object EntitlementBody(string code, decimal quota, string? effectiveFrom) => new
    {
        entitlementType = "CHILD_SICK", agreementCode = code, okVersion = "OK24", annualQuota = quota,
        accrualModel = "IMMEDIATE", resetMonth = 1, carryoverMax = 0m, proRateByPartTime = false,
        isPerEpisode = false, fullDayOnly = false, effectiveFrom,
    };

    private Task<HttpResponseMessage> PostEntitlementAsync(string code, decimal quota) =>
        _client.PostAsJsonAsync("/api/admin/entitlement-configs", EntitlementBody(code, quota, null));

    private async Task<Guid> LatestEntitlementIdAsync(string code) =>
        Guid.Parse((await ScalarStringAsync(
            "SELECT config_id::text FROM entitlement_configs WHERE agreement_code = @k AND effective_to IS NULL", code))!);

    private async Task PutEntitlementAsync(
        string code, decimal quota, long ifMatch, HttpStatusCode expected, string? effectiveFrom = null) =>
        await SendOkAsync(
            JsonRequest(HttpMethod.Put, $"/api/admin/entitlement-configs/{await LatestEntitlementIdAsync(code)}",
                EntitlementBody(code, quota, effectiveFrom ?? Iso(Today)), ifMatch),
            expected, "the entitlement edit");

    private async Task DeleteEntitlementAsync(string code, long ifMatch) =>
        await SendOkAsync(
            JsonRequest(HttpMethod.Delete, $"/api/admin/entitlement-configs/{await LatestEntitlementIdAsync(code)}", null, ifMatch),
            HttpStatusCode.NoContent, "the entitlement delete");

    private Task PutEligibilityAsync(string person, bool eligible, long? ifMatch) =>
        SendOkAsync(
            JsonRequest(HttpMethod.Put, $"/api/admin/employees/{person}/entitlement-eligibility/CHILD_SICK",
                new { eligible }, ifMatch, ifNoneMatch: ifMatch is null),
            HttpStatusCode.OK, "the eligibility PUT");

    private Task PutFactsAsync(string person, DateOnly from, bool onFlex, long? ifMatch, HttpStatusCode expected) =>
        SendOkAsync(
            JsonRequest(HttpMethod.Put, $"/api/admin/employees/{person}/hr-facts",
                new { effectiveFrom = Iso(from), onFlexScheme = onFlex }, ifMatch, ifNoneMatch: ifMatch is null),
            expected, $"the HR-facts PUT from {Iso(from)}");

    private async Task<Guid> OpenFactsIdAsync(string person) =>
        Guid.Parse((await ScalarStringAsync(
            "SELECT facts_id::text FROM employee_hr_facts WHERE employee_id = @k AND effective_to IS NULL AND status = 'ACTIVE'",
            person))!);

    private static object Custom(string date, string validFrom, string? agreementCode = null) => new
    {
        singleDate = date, kind = "PAID_DAY_OFF", part = "WHOLE_DAY", paidMode = "GIVEN_TO_ALL", validFrom, agreementCode,
    };

    /// <summary>Posts a customary day; the new row's id on 201, else <see cref="Guid.Empty"/>.</summary>
    private async Task<Guid> PostCustomAsync(string org, object body, HttpStatusCode expected)
    {
        using var rsp = await _client.PostAsJsonAsync($"/api/config/{org}/customary-days", body);
        await AssertStatusAsync(rsp, expected, "the customary-day create");
        return expected == HttpStatusCode.Created
            ? (await rsp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("customId").GetGuid()
            : Guid.Empty;
    }

    private Task AssignAsync(string person, string manager, DateOnly from, long? ifMatch, HttpStatusCode expected) =>
        SendOkAsync(
            JsonRequest(HttpMethod.Post, "/api/admin/reporting-lines",
                new { employeeId = person, managerId = manager, effectiveFrom = Iso(from) }, ifMatch, ifNoneMatch: ifMatch is null),
            expected, $"the approver assignment from {Iso(from)}");

    private Task RemoveLineAsync(string person, long ifMatch) =>
        SendOkAsync(JsonRequest(HttpMethod.Delete, $"/api/admin/reporting-lines/{person}", null, ifMatch),
            HttpStatusCode.NoContent, "the approver removal");

    private async Task<SaveRoleConfigOverrideResult> SaveOverrideAsync(string category, string right, DateOnly from)
    {
        var repo = new RoleConfigOverrideRepository(new DbConnectionFactory(Cs));
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var result = await repo.SupersedeAndCreateAsync(
            conn, tx, category, "AC", "OK24",
            new RoleConfigOverrideFields(right, null, null, null, null, null, null, null),
            from, "t157", "SYSTEM_SEED", expectedVersion: null);
        await tx.CommitAsync();
        return result;
    }

    // ═══ Seeding ═════════════════════════════════════════════════════════════

    private static string NewKey() => "t157w_" + Guid.NewGuid().ToString("N")[..12];

    private static string Iso(DateOnly date) =>
        date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A person of STY01 (AC, full time) with a profile, agreement-code and organisation row from 0001-01-01.
    /// Plain inserts (ruling 62 c), not <c>RegressionSeed</c>, whose inserts skip a refused row in silence.</summary>
    private async Task<string> SeedAsync()
    {
        var person = NewKey();
        await ExecAsync(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, primary_org_id, agreement_code, ok_version)
            VALUES (@p, @p, 'dev-only', @p, 'STY01', 'AC', 'OK24');
            INSERT INTO employee_profiles (employee_id, part_time_fraction, effective_from, employment_category)
            VALUES (@p, 1.000, '0001-01-01', 'Standard');
            INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from)
            VALUES (gen_random_uuid(), @p, 'AC', '0001-01-01');
            INSERT INTO user_organisations (assignment_id, user_id, org_id, effective_from)
            VALUES (gen_random_uuid(), @p, 'STY01', '0001-01-01')
            """, ("p", person));
        return person;
    }

    private async Task<string> NewOrgAsync()
    {
        var org = NewKey();
        await ExecAsync(
            """
            INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version)
            VALUES (@o, @o, 'ORGANISATION', NULL, '/' || @o || '/', 'AC', 'OK24')
            """, ("o", org));
        return org;
    }

    private Task SeedWageAsync(string type, string wageType, DateOnly from, DateOnly? to) =>
        ExecAsync(
            """
            INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, effective_from, effective_to)
            VALUES (@t, @w, 'OK24', 'AC', @f, @e)
            """, ("t", type), ("w", wageType), ("f", from), ("e", (object?)to ?? DBNull.Value));

    private Task SeedEntitlementAsync(string code, DateOnly from) =>
        ExecAsync(
            """
            INSERT INTO entitlement_configs (entitlement_type, agreement_code, ok_version, annual_quota, accrual_model,
                                             reset_month, pro_rate_by_part_time, effective_from)
            VALUES ('CHILD_SICK', @c, 'OK24', 2, 'IMMEDIATE', 1, FALSE, @f)
            """, ("c", code), ("f", from));

    // ═══ Reads ═══════════════════════════════════════════════════════════════

    private Task<string> ProfileRowsAsync(string person) =>
        RowsAsync("employee_profiles", "part_time_fraction", "employee_id", person);

    private Task<string> CodeRowsAsync(string person) =>
        RowsAsync("user_agreement_codes", "agreement_code", "user_id", person);

    private Task<string> OrganisationRowsAsync(string person) =>
        RowsAsync("user_organisations", "org_id", "user_id", person);

    private Task<string> LocalRowsAsync(string org) =>
        RowsAsync("local_agreement_profiles", "max_overtime_hours_per_period", "org_id", org);

    private Task<string> WageRowsAsync(string type) => RowsAsync("wage_type_mappings", "wage_type", "time_type", type);

    private Task<string> EntitlementRowsAsync(string code) =>
        RowsAsync("entitlement_configs", "annual_quota", "agreement_code", code);

    private Task<string> OverrideRowsAsync(string category) =>
        RowsAsync("role_config_overrides", "merarbejde_compensation_right", "employment_category", category);

    private Task<string> EligibilityRowsAsync(string person) =>
        RowsAsync("employee_entitlement_eligibility", "eligible", "employee_id", person);

    private Task<string> FactsRowsAsync(string person) =>
        RowsAsync("employee_hr_facts", "on_flex_scheme", "employee_id", person, "AND status = 'ACTIVE'");

    private Task<string> CustomRowsAsync(string org) =>
        RowsAsync("customary_days", "agreement_code", "org_id", org, "AND status = 'ACTIVE'",
            from: "valid_from", to: "valid_to");

    private Task<string> LineRowsAsync(string person) =>
        RowsAsync("reporting_lines", "manager_id", "employee_id", person);

    /// <summary>The key's rows as <c>from..to=value</c>, by start then end (open last), one space apart.</summary>
    private async Task<string> RowsAsync(
        string table, string value, string keyColumn, string key, string filter = "",
        string from = "effective_from", string to = "effective_to") =>
        (await ScalarStringAsync(
            $"""
            SELECT COALESCE(string_agg(
                       to_char({from}, 'YYYY-MM-DD') || '..' || COALESCE(to_char({to}, 'YYYY-MM-DD'), '')
                       || '=' || COALESCE({value}::text, ''), ' ' ORDER BY {from}, {to} NULLS LAST), '')
            FROM {table} WHERE {keyColumn} = @k {filter}
            """, key))!;

    private async Task<string?> ScalarStringAsync(string sql, string key)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // the sql is built from this class's literals; the key is a parameter.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("k", key);
        return (string?)await cmd.ExecuteScalarAsync();
    }

    private async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // each sql is a literal at its call site; values are parameters.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }
}
