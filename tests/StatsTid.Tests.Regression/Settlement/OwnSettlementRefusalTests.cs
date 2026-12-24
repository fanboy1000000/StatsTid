using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Overtime;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// One database and one host for <see cref="OwnSettlementRefusalTests"/>: no leaver job (so a seeded departed state stays as seeded
/// and nothing else settles), no go-live, the clock fixed at Thursday 5 March 2026, and every log record captured.
/// </summary>
public sealed class OwnSettlementFixture : IAsyncLifetime
{
    public static readonly DateOnly Clock = new(2026, 3, 5);

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    public WebApplicationFactory<Program> Host { get; private set; } = null!;
    public string ConnectionString { get; private set; } = null!;
    public OvertimeSelfDecisionFixture.CapturingLogProvider Logs { get; } = new();

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        ConnectionString = _harness.ConnectionString;
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(ConnectionString);
        _factory = new StatsTidWebApplicationFactory(ConnectionString, withoutLeaverJob: true);
        Host = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedTimeProvider(Clock)));
            builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        });
        _ = Host.CreateClient(); // boot seeders
    }

    public async Task DisposeAsync()
    {
        Host?.Dispose();
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }
}

/// <summary>
/// S155 / TASK-15503-T (criteria D-6, D-7; contract K4; SEC-065) - nobody handles their own vacation settlement.
///
/// <para>
/// <b>In plain language.</b> At year end a person's vacation is settled: carried over, paid out or lost. HR can reverse or decide
/// such a settlement, record an agreement to carry days over (create or edit), mark a payout as reconciled, and request a payout for
/// somebody who has left. None of these may be done on one's own record: a second administrator does it. The refusal is 403
/// <c>{ error: "Access denied", reason }</c>, comes right after the access check and before any body or header check, writes nothing
/// and logs one warning naming the clause <c>own-settlement</c>. A person who has left gets the departed sentence instead (a deactivated person
/// on the two agreement doors: "Target employee not found"). Each refusal has a control: another HR user, sending the same request on the same person, is not refused by this check.
/// </para>
///
/// <para>
/// <b>Fixture.</b> Each fact seeds its own person in STY01; the acting person's id IS the subject's id. "Nothing written" is one
/// snapshot (<see cref="TrailAsync"/>) of the settlement, agreement and payout-request rows, their audit tables, the person's outbox
/// events, audit-projection rows, balance rows and user row, taken before and after. The HTTP request log is not part of it.
/// Docker-gated.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class OwnSettlementRefusalTests : IClassFixture<OwnSettlementFixture>
{
    // Literals from contract K4 and the departed rule, never the production constants.
    private const string OwnReason =
        "Own vacation settlement cannot be handled by the person it concerns; a second administrator must do it";
    private const string DepartedReason = "A departed employee cannot act on their own record";
    private const string AccessReason = "Actor scope does not cover target organization";
    private const string OwnClause = "own-settlement";
    private const string DepartedClause = "departed-self";

    private const string OrgId = "STY01";
    private const string DisjointOrg = "STY05";
    private const string VacationType = "VACATION";
    private const string OtherHr = "hr_s155_other";
    private const int Year = 2025;
    private static readonly DateOnly EndDate = new(2026, 2, 28); // before the clock, inside the five-day grace

    private readonly OwnSettlementFixture _fx;

    private sealed record Person(string Id, int ReversalYear);

    public OwnSettlementRefusalTests(OwnSettlementFixture fx) => _fx = fx;

    public enum Door { Reversal, Resolve, TransferPost, TransferPut, Reconcile, Payout }

    /// <summary>The person's state: employed; deactivated after their last day; still active but past it (the grace).</summary>
    private enum Standing { Employed, Deactivated, Grace }

    private enum Defect { NoVersionHeader, UnknownMode, MissingYear, UnknownDisposition, ParkedDisposition, WrongType, EmptyBody }

    public static IEnumerable<object[]> DoorsAndRoles() =>
        from door in Enum.GetValues<Door>()
        from role in new[] { StatsTidRoles.LocalHR, StatsTidRoles.LocalAdmin, StatsTidRoles.GlobalAdmin }
        select new object[] { door, role };

    // The create (POST) takes no version header, so it has no row here.
    public static IEnumerable<object[]> HeaderDoorsAndRoles() =>
        DoorsAndRoles().Where(r => (Door)r[0] != Door.TransferPost);

    public static TheoryData<Door, string> BodyDefects() => new()
    {
        { Door.Reversal, nameof(Defect.UnknownMode) },
        { Door.Reversal, nameof(Defect.MissingYear) },
        { Door.Resolve, nameof(Defect.UnknownDisposition) },
        { Door.Resolve, nameof(Defect.ParkedDisposition) },
        { Door.TransferPost, nameof(Defect.WrongType) },
        { Door.TransferPut, nameof(Defect.WrongType) },
        { Door.Payout, nameof(Defect.EmptyBody) },
    };

    // ─── employed persons ───────────────────────────────────────────────────────────

    /// <summary>
    /// D-6 and D-7 (active). HR, a local and a global administrator, on their own record, with a complete and valid request: 403,
    /// the settlement sentence, nothing written, one <c>own-settlement</c> warning. Another HR user sending the same request is not
    /// refused: the reversal, decision and reconciliation answer 200, the agreement 201 (create) or 200 (edit). The payout request
    /// on an employed person answers 422 for them: no request could be made for an active person before this rule either.
    /// <para><b>Red conditions.</b> The doors ask only the access check, so the first assertion fails with
    /// "expected 403, got 200" (reversal, decision, edit, reconcile), "got 201" (create) or "got 422" (payout request).</para>
    /// </summary>
    [Theory]
    [MemberData(nameof(DoorsAndRoles))]
    [Trait("S155", "RED")]
    public async Task OwnRecord_Active_403_NothingWritten_OneWarning_AnotherHrNotRefused(Door door, string role)
    {
        var person = await ArrangeAsync(door, Standing.Employed);

        await AssertRefusedAsync(person.Id, Request(door, person), person.Id, role, OwnReason, OwnClause);

        using var other = ClientFor(OtherHr, StatsTidRoles.LocalHR, OrgId);
        await AssertStatusAsync(SuccessFor(door, Standing.Employed), await other.SendAsync(Request(door, person)));
    }

    /// <summary>
    /// D-6 "also without a version header": the own-settlement check comes before the header check, so the answer is 403 and not
    /// 428. Another HR user sending the same header-less request gets the 428, which shows the header check is live.
    /// <para><b>Red conditions.</b> The header parse answers first: "expected 403, got 428".</para>
    /// </summary>
    [Theory]
    [MemberData(nameof(HeaderDoorsAndRoles))]
    [Trait("S155", "RED")]
    public async Task OwnRecord_Active_NoVersionHeader_403_Not428(Door door, string role)
    {
        var person = await ArrangeAsync(door, Standing.Employed);

        await AssertRefusedAsync(person.Id, Request(door, person, Defect.NoVersionHeader), person.Id, role, OwnReason, OwnClause);

        using var other = ClientFor(OtherHr, StatsTidRoles.LocalHR, OrgId);
        await AssertStatusAsync((HttpStatusCode)428, await other.SendAsync(Request(door, person, Defect.NoVersionHeader)));
    }

    /// <summary>
    /// K4 "access, own settlement, then body and headers": a body the door would reject still gets the own-settlement 403. Another
    /// HR user sending the same bad body gets the 422.
    /// <para><b>Red conditions.</b> The body check answers first: "expected 403, got 422".</para>
    /// </summary>
    [Theory]
    [MemberData(nameof(BodyDefects))]
    [Trait("S155", "RED")]
    public async Task OwnRecord_Active_BadBody_403_Not422(Door door, string defectName)
    {
        var defect = Enum.Parse<Defect>(defectName);
        var person = await ArrangeAsync(door, Standing.Employed);

        await AssertRefusedAsync(person.Id, Request(door, person, defect), person.Id, StatsTidRoles.LocalHR, OwnReason, OwnClause);

        using var other = ClientFor(OtherHr, StatsTidRoles.LocalHR, OrgId);
        await AssertStatusAsync(HttpStatusCode.UnprocessableEntity, await other.SendAsync(Request(door, person, defect)));
    }

    /// <summary>
    /// The reversal that also corrects the end date (the second way of reversing) on one's own record gets the same settlement
    /// sentence. Another HR user is not refused: on this host without go-live they reach the 409 of the dormant settlement.
    /// <para><b>Red conditions.</b> The end-date check answers with its own sentence, so the reason differs:
    /// "Own employment end date cannot be modified; a second administrator must perform this change".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task OwnRecord_Active_ReversalWithEndDate_403_SettlementSentence()
    {
        var person = await ArrangeAsync(Door.Reversal, Standing.Employed);

        await AssertRefusedAsync(person.Id, ReversalWithEndDate(person), person.Id, StatsTidRoles.LocalHR, OwnReason, OwnClause);

        using var other = ClientFor(OtherHr, StatsTidRoles.LocalHR, OrgId);
        await AssertStatusAsync(HttpStatusCode.Conflict, await other.SendAsync(ReversalWithEndDate(person)));
    }

    /// <summary>
    /// K4 order, first step: the access check comes before the own-settlement check. An HR user whose scope does not cover their
    /// own organisation gets the access refusal and no <c>own-settlement</c> warning; a covering HR user is served.
    /// <para><b>Guard.</b> Mutation: the own-settlement check placed before the access check turns the reason into the settlement
    /// sentence.</para>
    /// </summary>
    [Theory]
    [InlineData(Door.Reversal)]
    [InlineData(Door.Resolve)]
    [InlineData(Door.TransferPost)]
    [InlineData(Door.TransferPut)]
    [InlineData(Door.Reconcile)]
    [InlineData(Door.Payout)]
    [Trait("S155", "GUARD")]
    public async Task OwnRecord_NoAccess_GetsTheAccessRefusal_NotTheOwnOne(Door door)
    {
        var person = await ArrangeAsync(door, Standing.Employed);
        var ownWarnings = Warnings(OwnClause);

        await AssertRefusedBodyAsync(person.Id, Request(door, person), person.Id, StatsTidRoles.LocalHR, DisjointOrg, AccessReason);
        Assert.Equal(ownWarnings, Warnings(OwnClause));

        using var other = ClientFor(OtherHr, StatsTidRoles.LocalHR, OrgId);
        await AssertStatusAsync(SuccessFor(door, Standing.Employed), await other.SendAsync(Request(door, person)));
    }

    /// <summary>
    /// K4: on the reversal the check of <c>mode</c> also moves behind the access check. An HR user without access sending an unknown
    /// mode for somebody else gets 403; an HR user with access gets the 422.
    /// <para><b>Red conditions.</b> The mode is judged first: "expected 403, got 422".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task Reversal_UnknownMode_WithoutAccess_403_Not422()
    {
        var person = await ArrangeAsync(Door.Reversal, Standing.Employed);
        var before = await TrailAsync(person.Id);

        using var outsider = ClientFor("hr_s155_outside", StatsTidRoles.LocalHR, DisjointOrg);
        await AssertStatusAsync(HttpStatusCode.Forbidden,
            await outsider.SendAsync(Request(Door.Reversal, person, Defect.UnknownMode)));
        Assert.Equal(before, await TrailAsync(person.Id));

        using var other = ClientFor(OtherHr, StatsTidRoles.LocalHR, OrgId);
        await AssertStatusAsync(HttpStatusCode.UnprocessableEntity,
            await other.SendAsync(Request(Door.Reversal, person, Defect.UnknownMode)));
    }

    // ─── departed persons ───────────────────────────────────────────────────────────

    /// <summary>
    /// A person who has left, acting on their own record with a still-valid token, gets the departed sentence and one
    /// <c>departed-self</c> warning, never the settlement one. The reversal, decision, reconciliation and payout request are tried
    /// by a deactivated person; the agreement doors by a person past their last day but not yet deactivated (the deactivated case is
    /// <see cref="DeactivatedSelf_AgreementDoors_TargetNotFound"/>). Another HR user is not refused.
    /// <para><b>Guard.</b> Mutation: the own-settlement check placed before the access check gives the settlement sentence and an
    /// <c>own-settlement</c> warning.</para>
    /// </summary>
    [Theory]
    [InlineData(Door.Reversal, false)]
    [InlineData(Door.Resolve, false)]
    [InlineData(Door.Reconcile, false)]
    [InlineData(Door.Payout, false)]
    [InlineData(Door.TransferPost, true)]
    [InlineData(Door.TransferPut, true)]
    [Trait("S155", "GUARD")]
    public async Task DepartedSelf_DepartedSentence_AnotherHrNotRefused(Door door, bool grace)
    {
        var standing = grace ? Standing.Grace : Standing.Deactivated;
        var person = await ArrangeAsync(door, standing);
        var ownWarnings = Warnings(OwnClause);

        await AssertRefusedAsync(person.Id, Request(door, person), person.Id, StatsTidRoles.LocalHR, DepartedReason, DepartedClause);
        Assert.Equal(ownWarnings, Warnings(OwnClause));

        using var other = ClientFor(OtherHr, StatsTidRoles.LocalHR, OrgId);
        await AssertStatusAsync(SuccessFor(door, standing), await other.SendAsync(Request(door, person)));
    }

    /// <summary>
    /// A DEACTIVATED person on their own record through the two agreement doors keeps 403 "Target employee not found": those doors'
    /// access check reads active people only, and the S155 ruling (step0b-c2, 8) leaves it so. No settlement warning. No control
    /// through these doors, which refuse every HR user for a deactivated person; the grace rows of
    /// <see cref="DepartedSelf_DepartedSentence_AnotherHrNotRefused"/> are the departed case with one.
    /// <para><b>Guard.</b> Mutation: the own-settlement check placed before the access check gives the settlement sentence.</para>
    /// </summary>
    [Theory]
    [InlineData(Door.TransferPost)]
    [InlineData(Door.TransferPut)]
    [Trait("S155", "GUARD")]
    public async Task DeactivatedSelf_AgreementDoors_TargetNotFound(Door door)
    {
        var person = await ArrangeAsync(door, Standing.Deactivated);
        var ownWarnings = Warnings(OwnClause);

        await AssertRefusedBodyAsync(
            person.Id, Request(door, person), person.Id, StatsTidRoles.LocalHR, OrgId, "Target employee not found");
        Assert.Equal(ownWarnings, Warnings(OwnClause));
    }

    /// <summary>
    /// D-7: a departed person's reversal that also corrects the end date gets the departed sentence, like every other door. Another
    /// HR user reaches the dormant settlement's 409.
    /// <para><b>Red conditions.</b> The end-date check runs before the access check, so the reason is
    /// "Own employment end date cannot be modified; a second administrator must perform this change" (both 403).</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task DepartedSelf_ReversalWithEndDate_DepartedSentence()
    {
        var person = await ArrangeAsync(Door.Reversal, Standing.Deactivated);
        var ownWarnings = Warnings(OwnClause);

        await AssertRefusedAsync(person.Id, ReversalWithEndDate(person), person.Id, StatsTidRoles.LocalHR, DepartedReason, DepartedClause);
        Assert.Equal(ownWarnings, Warnings(OwnClause));

        using var other = ClientFor(OtherHr, StatsTidRoles.LocalHR, OrgId);
        await AssertStatusAsync(HttpStatusCode.Conflict, await other.SendAsync(ReversalWithEndDate(person)));
    }

    // ─── assertions ─────────────────────────────────────────────────────────────────

    /// <summary>403 with exactly the two contract members, nothing written, and exactly one new warning naming the clause.</summary>
    private async Task AssertRefusedAsync(
        string subject, HttpRequestMessage request, string actor, string role, string reason, string clause)
    {
        var warnings = Warnings(clause);
        await AssertRefusedBodyAsync(subject, request, actor, role, OrgId, reason);
        Assert.Equal(warnings + 1, Warnings(clause));
    }

    private async Task AssertRefusedBodyAsync(
        string subject, HttpRequestMessage request, string actor, string role, string actorScope, string reason)
    {
        var before = await TrailAsync(subject);

        using var client = ClientFor(actor, role, actorScope);
        var rsp = await client.SendAsync(request);

        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Forbidden, $"expected 403, got {(int)rsp.StatusCode}: {raw}");
        using var doc = JsonDocument.Parse(raw);
        Assert.Equal(new[] { "error", "reason" },
            doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.Equal("Access denied", doc.RootElement.GetProperty("error").GetString());
        Assert.Equal(reason, doc.RootElement.GetProperty("reason").GetString());

        Assert.Equal(before, await TrailAsync(subject));
    }

    private static async Task AssertStatusAsync(HttpStatusCode expected, HttpResponseMessage rsp)
    {
        var raw = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == expected, $"expected {(int)expected}, got {(int)rsp.StatusCode}: {raw}");
    }

    private int Warnings(string clause) => _fx.Logs.Snapshot()
        .Count(r => r.Level == LogLevel.Warning && r.Message.Contains(clause, StringComparison.Ordinal));

    private static HttpStatusCode SuccessFor(Door door, Standing standing) => door switch
    {
        Door.TransferPost => HttpStatusCode.Created,
        Door.Payout => standing == Standing.Employed ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.Created,
        _ => HttpStatusCode.OK,
    };

    // ─── requests ───────────────────────────────────────────────────────────────────

    private static HttpRequestMessage Request(Door door, Person person, Defect? defect = null)
    {
        var subject = person.Id;
        var type = defect == Defect.WrongType ? "SPECIAL_HOLIDAY" : VacationType;
        var (method, url, body) = door switch
        {
            Door.Reversal => (HttpMethod.Post, $"/api/admin/employees/{subject}/settlement-reversal", (object)new
            {
                entitlementYear = defect == Defect.MissingYear ? (int?)null : person.ReversalYear,
                expectedSettlementSequence = 1,
                mode = defect == Defect.UnknownMode ? "REVERSE" : "BARE",
            }),
            Door.Resolve => (HttpMethod.Post, $"/api/vacation-settlements/{subject}/{VacationType}/{Year}/resolve",
                new { disposition = defect switch { Defect.UnknownDisposition => "BOGUS", Defect.ParkedDisposition => "MODREGNING", _ => "FORFEIT" } }),
            Door.TransferPost or Door.TransferPut => (door == Door.TransferPost ? HttpMethod.Post : HttpMethod.Put,
                $"/api/vacation-transfer-agreements/{subject}",
                new
                {
                    entitlementYear = Year,
                    entitlementType = type,
                    transferDays = 3m,
                    agreementDate = "2026-03-01",
                }),
            Door.Reconcile => (HttpMethod.Post, $"/api/vacation-settlements/{subject}/{VacationType}/{Year}/reconcile-payout",
                new { }),
            _ => (HttpMethod.Post, $"/api/admin/employees/{subject}/termination-payout-request",
                defect == Defect.EmptyBody
                    ? new { }
                    : (object)new { entitlementYear = Year, expectedSettlementSequence = 1, requestDate = "2026-03-01" }),
        };

        var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, body.GetType()) };
        if (door != Door.TransferPost && defect != Defect.NoVersionHeader)
            request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        return request;
    }

    private static HttpRequestMessage ReversalWithEndDate(Person person)
    {
        var subject = person.Id;
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/admin/employees/{subject}/settlement-reversal")
        {
            Content = JsonContent.Create(new
            {
                entitlementYear = person.ReversalYear,
                expectedSettlementSequence = 1,
                mode = "REVERSE_AND_SUPERSEDE",
                hasEndDateCorrection = true,
                correctedEndDate = (string?)null,
                expectedUserVersion = 1,
            }),
        };
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        return request;
    }

    // ─── seeding ────────────────────────────────────────────────────────────────────

    /// <summary>A new person in STY01 with what the door needs for another HR user's request to succeed.</summary>
    private async Task<Person> ArrangeAsync(Door door, Standing standing)
    {
        var subject = "s155_own_" + Guid.NewGuid().ToString("N")[..10];
        await RegressionSeed.SeedEmployeeAsync(_fx.ConnectionString, subject, OrgId, "AC", "OK24");

        if (standing != Standing.Employed)
        {
            await ExecAsync(
                "UPDATE users SET employment_end_date = @end, is_active = @active, end_date_deactivated = NOT @active WHERE user_id = @u",
                ("u", subject), ("end", EndDate), ("active", standing == Standing.Grace));
        }

        // The year-end settlement of an employed person is last year's (closed); a leaver's is the year they left in.
        var reversalYear = standing == Standing.Employed ? Year - 1 : Year;

        switch (door)
        {
            case Door.Reversal:
                // A real settlement, as the close service writes it: the termination one for a leaver, the year-end one else.
                await SettleAsync(subject, standing == Standing.Employed ? "YEAR_END" : "TERMINATION", reversalYear);
                break;
            case Door.Resolve:
                await SeedSettlementAsync(subject, "PENDING_REVIEW", "YEAR_END", payout: 0m, forfeit: 5m);
                break;
            case Door.Reconcile:
                await SeedSettlementAsync(subject, "SETTLED", "YEAR_END", payout: 5m, forfeit: 0m);
                break;
            case Door.TransferPut:
                await ExecAsync(
                    """
                    INSERT INTO vacation_transfer_agreements
                        (employee_id, entitlement_year, entitlement_type, transfer_days, agreement_date, recorded_by, version)
                    VALUES (@u, @y, 'VACATION', 2, DATE '2026-02-02', 'hr_s155_seed', 1)
                    """, ("u", subject), ("y", Year));
                break;
            case Door.Payout:
                if (standing == Standing.Employed)
                    await SeedSettlementAsync(subject, "SETTLED", "TERMINATION", payout: 0m, forfeit: 0m);
                else
                    await SettleAsync(subject, "TERMINATION", Year);
                break;
        }

        return new Person(subject, reversalYear);
    }

    private async Task SettleAsync(string subject, string trigger, int year)
    {
        var services = _fx.Host.Services;
        var service = services.GetRequiredService<VacationSettlementService>();
        await using var conn = services.GetRequiredService<DbConnectionFactory>().Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var outcome = await service.SettleAsync(subject, VacationType, year, trigger, conn, tx, leaverGoLiveFloor: null);
        await tx.CommitAsync();
        Assert.True(outcome.DidSettle, $"the {trigger} settle drive must produce the settlement row");
    }

    private Task SeedSettlementAsync(string subject, string state, string trigger, decimal payout, decimal forfeit)
    {
        var snapshot = JsonSerializer.Serialize(new
        {
            recordedAbsences = Array.Empty<object>(),
            earned = 25m,
            used = 0m,
            planned = 0m,
            carryoverIn = 0m,
            annualQuota = 25m,
            carryoverMax = 5m,
            resetMonth = 9,
            okVersion = "OK24",
            transferAgreementDays = 0m,
            isFeriehindret = false,
            settlementBoundaryDate = EndDate.ToString("yyyy-MM-dd"),
            crystallizedDays = 12.5m,
            terminationDate = EndDate.ToString("yyyy-MM-dd"),
            crystallizationBasis = "S26_WHOLE_MONTH",
        });
        return ExecAsync(
            """
            INSERT INTO vacation_settlements
                (employee_id, entitlement_type, entitlement_year, sequence,
                 settlement_state, trigger, snapshot, transfer_days, payout_days, forfeit_days, version)
            VALUES (@u, 'VACATION', @y, 1, @state, @trigger, @snapshot::jsonb, 0, @payout, @forfeit, 1)
            """,
            ("u", subject), ("y", Year), ("state", state), ("trigger", trigger), ("snapshot", snapshot),
            ("payout", payout), ("forfeit", forfeit));
    }

    // ─── reads, clients ─────────────────────────────────────────────────────────────

    /// <summary>Everything a settlement door can write for one person, as one comparable string.</summary>
    private async Task<string> TrailAsync(string subject)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT concat_ws('|',
              (SELECT string_agg(t::text, ';' ORDER BY t::text) FROM vacation_settlements t WHERE employee_id = @u),
              (SELECT string_agg(t::text, ';' ORDER BY t::text) FROM vacation_transfer_agreements t WHERE employee_id = @u),
              (SELECT string_agg(t::text, ';' ORDER BY t::text) FROM termination_payout_requests t WHERE employee_id = @u),
              (SELECT string_agg(t::text, ';' ORDER BY t::text) FROM entitlement_balances t WHERE employee_id = @u),
              (SELECT COUNT(*) FROM vacation_settlement_audit WHERE employee_id = @u),
              (SELECT COUNT(*) FROM vacation_transfer_agreement_audit WHERE employee_id = @u),
              (SELECT COUNT(*) FROM outbox_events WHERE stream_id LIKE '%' || @u || '%' OR event_payload::text LIKE '%' || @u || '%'),
              (SELECT COUNT(*) FROM audit_projection WHERE target_resource_id = @u),
              (SELECT concat_ws(',', version, is_active, employment_end_date) FROM users WHERE user_id = @u))
            """, conn);
        cmd.Parameters.AddWithValue("u", subject);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // the SQL is a literal from this class; values are parameters
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>A token for <paramref name="actorId"/> with one role, scoped to one organisation (a global administrator: all).</summary>
    private HttpClient ClientFor(string actorId, string role, string orgId)
    {
        var scope = role == StatsTidRoles.GlobalAdmin
            ? new RoleScope(role, "/", "GLOBAL")
            : new RoleScope(role, orgId, "ORG_ONLY");
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!",
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: actorId, name: actorId, role: role, agreementCode: "AC", orgId: orgId, scopes: new[] { scope });
        var client = _fx.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
