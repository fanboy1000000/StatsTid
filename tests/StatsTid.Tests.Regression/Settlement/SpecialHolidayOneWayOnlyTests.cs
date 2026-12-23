using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// S153 P-10c (without waiting), QUAL-349, contract C8 last point: a payout of særlige feriedage
/// (<c>SPECIAL_HOLIDAY</c>, line bucket <c>GODTGOERELSE_S15S17</c>) is handled ONE way only, prepared
/// for payroll or settled by hand, checked from both sides. Both sides are identified by the
/// settlement row's sequence, so a payout that was reversed and settled again can still be paid.
/// The hand route runs over the real Backend; the emitter is the real one, one drain at a time
/// (<see cref="SettlementEmitterFixture"/>).
/// </summary>
[Trait("Category", "Docker")]
public sealed class SpecialHolidayOneWayOnlyTests : IAsyncLifetime
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const int Year = 2022;
    private const int VacationYear = 2024;

    /// <summary>The refusal the hand route already gives. §24 is ordinary holiday's rule, so særlige feriedage leave it out.</summary>
    private static string AlreadyPreparedError(string entitlementType) =>
        (entitlementType == "VACATION" ? "The §24 payout line" : "The payout line") + " was already staged by the settlement-export emitter; " +
        "manual reconciliation is not permitted (reconcile XOR machine-claim).";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    private string Cs => _harness.ConnectionString;
    private DbConnectionFactory Factory => new(Cs);

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(Cs);
        _factory = new StatsTidWebApplicationFactory(Cs);
        _ = _factory.CreateClient(); // boot seeders
    }

    public async Task DisposeAsync()
    {
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    // ───────────────────────────── særlige feriedage ─────────────────────────────

    /// <summary>
    /// Red conditions: today the emitter does not look at the hand-settled marker for særlige
    /// feriedage and prepares a line, so the line count fails with "Expected: 0, Actual: 1".
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task SettledByHandFirst_ThenEmitter_PreparesNoLine_SkippedReconciled()
    {
        var emp = await SettlementEmitterFixture.SeedEmployeeAsync(Cs, "emp_s153_");
        await SeedSpecialHolidayRowAsync(emp, sequence: 1);
        var eventId = await WriteSpecialHolidayEventAsync(emp, sequence: 1);

        Assert.Equal(HttpStatusCode.OK, (await ReconcileAsync(emp, SettlementEmitterFixture.SpecialHolidayType, Year)).StatusCode);

        await DrainAsync(eventId);

        Assert.Equal(0L, await SettlementEmitterFixture.TotalLineCountAsync(Cs, emp));
        Assert.Equal("SKIPPED_RECONCILED", await SettlementEmitterFixture.InboxStatusForBucketAsync(
            Cs, eventId, SettlementEmitterFixture.GodtgoerelseBucket));
    }

    /// <summary>
    /// Red conditions: today the hand route looks only at <c>AUTO_PAYOUT_24</c> and accepts, so the
    /// status fails with "Expected: Conflict, Actual: OK".
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task PreparedFirst_ThenByHand_Returns409_SettlementRowUnchanged()
    {
        var emp = await SettlementEmitterFixture.SeedEmployeeAsync(Cs, "emp_s153_");
        await SeedSpecialHolidayRowAsync(emp, sequence: 1);
        var eventId = await WriteSpecialHolidayEventAsync(emp, sequence: 1);
        await DrainAsync(eventId);
        Assert.Equal(1L, await SettlementEmitterFixture.TotalLineCountAsync(Cs, emp));
        var rowBefore = await SettlementRowJsonAsync(emp, SettlementEmitterFixture.SpecialHolidayType, Year, 1);

        var rsp = await ReconcileAsync(emp, SettlementEmitterFixture.SpecialHolidayType, Year);

        await AssertAlreadyPreparedAsync(rsp, emp, SettlementEmitterFixture.SpecialHolidayType, Year, sequence: 1);
        Assert.Equal(rowBefore, await SettlementRowJsonAsync(emp, SettlementEmitterFixture.SpecialHolidayType, Year, 1));
        Assert.Equal(1L, await SettlementEmitterFixture.TotalLineCountAsync(Cs, emp));
    }

    /// <summary>
    /// A <c>PROCESSED</c> inbox row alone, without a line, also refuses the hand route (C8).
    /// Red conditions: today the route accepts, "Expected: Conflict, Actual: OK".
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task ProcessedRowWithoutLine_ThenByHand_Returns409_SettlementRowUnchanged()
    {
        var emp = await SettlementEmitterFixture.SeedEmployeeAsync(Cs, "emp_s153_");
        await SeedSpecialHolidayRowAsync(emp, sequence: 1);
        await ExecuteAsync(
            """
            INSERT INTO settlement_payroll_inbox
                (source_event_id, employee_id, entitlement_type, entitlement_year, sequence, bucket, processing_status)
            VALUES (@id, @e, 'SPECIAL_HOLIDAY', 2022, 1, 'GODTGOERELSE_S15S17', 'PROCESSED')
            """,
            ("id", Guid.NewGuid()), ("e", emp));
        Assert.Equal(0L, await SettlementEmitterFixture.TotalLineCountAsync(Cs, emp));
        var rowBefore = await SettlementRowJsonAsync(emp, SettlementEmitterFixture.SpecialHolidayType, Year, 1);

        var rsp = await ReconcileAsync(emp, SettlementEmitterFixture.SpecialHolidayType, Year);

        await AssertAlreadyPreparedAsync(rsp, emp, SettlementEmitterFixture.SpecialHolidayType, Year, sequence: 1);
        Assert.Equal(rowBefore, await SettlementRowJsonAsync(emp, SettlementEmitterFixture.SpecialHolidayType, Year, 1));
    }

    /// <summary>
    /// A line alone, without a <c>PROCESSED</c> inbox row, also refuses the hand route (C8). The emitter writes both
    /// together, so the row is deleted here; otherwise the inbox half of the check would answer for the line half.
    /// Red conditions (mutation): leave the special bucket, or the ordinary one, out of the line lookup; the status
    /// then fails with "Expected: Conflict, Actual: OK".
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("S153", "GATE")]
    public async Task LineWithoutProcessedRow_ThenByHand_Returns409(bool specialHoliday)
    {
        var emp = await SettlementEmitterFixture.SeedEmployeeAsync(Cs, "emp_s153_");
        Guid eventId;
        if (specialHoliday)
        {
            await SeedSpecialHolidayRowAsync(emp, sequence: 1);
            eventId = await WriteSpecialHolidayEventAsync(emp, sequence: 1);
        }
        else
        {
            await SettlementEmitterFixture.SeedSettledPayoutRowAsync(Cs, emp, payoutDays: 5m);
            eventId = await SettlementEmitterFixture.WriteAutoPaidOutEventAsync(Factory, emp, payoutDays: 5m);
        }
        await DrainAsync(eventId);
        await ExecuteAsync("DELETE FROM settlement_payroll_inbox WHERE employee_id = @e", ("e", emp));
        Assert.Equal(1L, await SettlementEmitterFixture.TotalLineCountAsync(Cs, emp));
        var type = specialHoliday ? SettlementEmitterFixture.SpecialHolidayType : SettlementEmitterFixture.VacationType;
        var year = specialHoliday ? Year : VacationYear;

        var rsp = await ReconcileAsync(emp, type, year);

        await AssertAlreadyPreparedAsync(rsp, emp, type, year, sequence: 1);
    }

    // ───────────────────────────── reversed, then settled again ─────────────────────────────

    /// <summary>
    /// A line prepared for the reversed sequence 1 does not stop HR settling sequence 3 by hand.
    /// Red conditions (mutation): drop <c>sequence = @sequence</c> from either half of the hand
    /// route's check for a prepared payout; the status then fails with "Expected: OK, Actual: Conflict".
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task ReversedAndSettledAgain_ByHand_IsStillAccepted()
    {
        var emp = await SettlementEmitterFixture.SeedEmployeeAsync(Cs, "emp_s153_");
        await PrepareThenReverseThenSettleAgainAsync(emp);

        var rsp = await ReconcileAsync(emp, SettlementEmitterFixture.SpecialHolidayType, Year);

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        using var body = JsonDocument.Parse(await rsp.Content.ReadAsStringAsync());
        Assert.Equal(3, body.RootElement.GetProperty("sequence").GetInt32());
    }

    /// <summary>
    /// The machine still prepares a line for sequence 3 after sequence 1 was prepared and reversed.
    /// Red conditions (mutation): make the emitter skip særlige feriedage when any settlement row of
    /// the same employee, type and year is <c>REVERSED</c> (the sequence dropped from the probe); the
    /// line count at sequence 3 then fails with "Expected: 1, Actual: 0".
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task ReversedAndSettledAgain_ByMachine_IsStillPrepared()
    {
        var emp = await SettlementEmitterFixture.SeedEmployeeAsync(Cs, "emp_s153_");
        await PrepareThenReverseThenSettleAgainAsync(emp);
        var eventId = await WriteSpecialHolidayEventAsync(emp, sequence: 3);

        await DrainAsync(eventId);

        Assert.Equal(1L, await SettlementEmitterFixture.LineCountAsync(
            Cs, emp, year: Year, sequence: 3, bucket: SettlementEmitterFixture.GodtgoerelseBucket,
            entitlementType: SettlementEmitterFixture.SpecialHolidayType));
    }

    /// <summary>
    /// A hand-settled, reversed sequence 1 does not stop the machine preparing sequence 3. The reversal
    /// is set by SQL: no route reverses a hand-settled payout today.
    /// Red conditions (mutation): drop <c>sequence = @sequence</c> from the emitter's hand-settled
    /// check; the line count at sequence 3 then fails with "Expected: 1, Actual: 0".
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task SettledByHandThenReversedAndSettledAgain_ByMachine_IsStillPrepared()
    {
        var emp = await SettlementEmitterFixture.SeedEmployeeAsync(Cs, "emp_s153_");
        await SeedSpecialHolidayRowAsync(emp, sequence: 1);
        Assert.Equal(HttpStatusCode.OK, (await ReconcileAsync(emp, SettlementEmitterFixture.SpecialHolidayType, Year)).StatusCode);
        await ReverseSequence1Async(emp);
        await SeedSpecialHolidayRowAsync(emp, sequence: 3);
        var eventId = await WriteSpecialHolidayEventAsync(emp, sequence: 3);

        await DrainAsync(eventId);

        Assert.Equal(1L, await SettlementEmitterFixture.LineCountAsync(
            Cs, emp, year: Year, sequence: 3, bucket: SettlementEmitterFixture.GodtgoerelseBucket,
            entitlementType: SettlementEmitterFixture.SpecialHolidayType));
    }

    // ───────────────────────────── ordinary holiday, unchanged ─────────────────────────────

    /// <summary>
    /// Red conditions (mutation): remove the emitter's hand-settled check for ordinary holiday; the
    /// line count then fails with "Expected: 0, Actual: 1".
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task OrdinaryHoliday_SettledByHandFirst_ThenEmitter_PreparesNoLine()
    {
        var emp = await SettlementEmitterFixture.SeedEmployeeAsync(Cs, "emp_s153_");
        await SettlementEmitterFixture.SeedSettledPayoutRowAsync(Cs, emp, payoutDays: 5m);
        var eventId = await SettlementEmitterFixture.WriteAutoPaidOutEventAsync(Factory, emp, payoutDays: 5m);

        Assert.Equal(HttpStatusCode.OK, (await ReconcileAsync(emp, SettlementEmitterFixture.VacationType, VacationYear)).StatusCode);

        await DrainAsync(eventId);

        Assert.Equal(0L, await SettlementEmitterFixture.TotalLineCountAsync(Cs, emp));
        Assert.Equal("SKIPPED_RECONCILED", await SettlementEmitterFixture.InboxStatusForBucketAsync(
            Cs, eventId, SettlementEmitterFixture.AutoPayoutBucket));
    }

    /// <summary>
    /// Red conditions (mutation): make the hand route's check look at <c>GODTGOERELSE_S15S17</c>
    /// INSTEAD of <c>AUTO_PAYOUT_24</c>; the status then fails with "Expected: Conflict, Actual: OK".
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task OrdinaryHoliday_PreparedFirst_ThenByHand_Returns409_SettlementRowUnchanged()
    {
        var emp = await SettlementEmitterFixture.SeedEmployeeAsync(Cs, "emp_s153_");
        await SettlementEmitterFixture.SeedSettledPayoutRowAsync(Cs, emp, payoutDays: 5m);
        var eventId = await SettlementEmitterFixture.WriteAutoPaidOutEventAsync(Factory, emp, payoutDays: 5m);
        await DrainAsync(eventId);
        Assert.Equal(1L, await SettlementEmitterFixture.TotalLineCountAsync(Cs, emp));
        var rowBefore = await SettlementRowJsonAsync(emp, SettlementEmitterFixture.VacationType, VacationYear, 1);

        var rsp = await ReconcileAsync(emp, SettlementEmitterFixture.VacationType, VacationYear);

        await AssertAlreadyPreparedAsync(rsp, emp, SettlementEmitterFixture.VacationType, VacationYear, sequence: 1);
        Assert.Equal(rowBefore, await SettlementRowJsonAsync(emp, SettlementEmitterFixture.VacationType, VacationYear, 1));
    }

    // ─────────────────────────────── helpers ───────────────────────────────

    /// <summary>Sequence 1 prepared by the machine, its row then REVERSED, and the payout settled again
    /// as sequence 3 (generation g takes row sequence 2g−1).</summary>
    private async Task PrepareThenReverseThenSettleAgainAsync(string employeeId)
    {
        await SeedSpecialHolidayRowAsync(employeeId, sequence: 1);
        var eventId = await WriteSpecialHolidayEventAsync(employeeId, sequence: 1);
        await DrainAsync(eventId);
        Assert.Equal(1L, await SettlementEmitterFixture.TotalLineCountAsync(Cs, employeeId));
        await ReverseSequence1Async(employeeId);
        await SeedSpecialHolidayRowAsync(employeeId, sequence: 3);
    }

    private Task ReverseSequence1Async(string employeeId) => ExecuteAsync(
        """
        UPDATE vacation_settlements SET settlement_state = 'REVERSED', version = version + 1
        WHERE employee_id = @e AND entitlement_type = 'SPECIAL_HOLIDAY' AND entitlement_year = 2022 AND sequence = 1
        """,
        ("e", employeeId));

    /// <summary>A SETTLED year-end særlige-feriedage row with 5 payout days, version 1.</summary>
    private Task SeedSpecialHolidayRowAsync(string employeeId, int sequence) => ExecuteAsync(
        """
        INSERT INTO vacation_settlements
            (employee_id, entitlement_type, entitlement_year, sequence,
             settlement_state, trigger, snapshot, transfer_days, payout_days, forfeit_days, version)
        VALUES (@e, 'SPECIAL_HOLIDAY', 2022, @seq, 'SETTLED', 'YEAR_END', @snapshot::jsonb, 0, 5, 0, 1)
        """,
        ("e", employeeId), ("seq", sequence),
        ("snapshot", SettlementEmitterFixture.BuildSnapshotJson(
            "AC", "OK24", null, SettlementEmitterFixture.BoundaryDate, payoutDays: 5m)));

    private Task<Guid> WriteSpecialHolidayEventAsync(string employeeId, int sequence) =>
        SettlementEmitterFixture.WriteSaerligeFeriedagePaidOutEventAsync(
            Factory, employeeId, payoutDays: 5m, year: Year, sequence: sequence);

    /// <summary>One real drain, until the event has any inbox row.</summary>
    private Task DrainAsync(Guid eventId) => SettlementEmitterFixture.ProcessOnceAsync(
        SettlementEmitterFixture.BuildEmitter(Factory),
        until: async () => await SettlementEmitterFixture.InboxStatusAsync(Cs, eventId) is not null);

    private static async Task AssertAlreadyPreparedAsync(
        HttpResponseMessage rsp, string employeeId, string entitlementType, int year, int sequence)
    {
        Assert.Equal(HttpStatusCode.Conflict, rsp.StatusCode);
        using var body = JsonDocument.Parse(await rsp.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal(
            new[] { "employeeId", "entitlementType", "entitlementYear", "error", "sequence" },
            root.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(AlreadyPreparedError(entitlementType), root.GetProperty("error").GetString());
        Assert.Equal(employeeId, root.GetProperty("employeeId").GetString());
        Assert.Equal(entitlementType, root.GetProperty("entitlementType").GetString());
        Assert.Equal(year, root.GetProperty("entitlementYear").GetInt32());
        Assert.Equal(sequence, root.GetProperty("sequence").GetInt32());
    }

    /// <summary>The hand route, as LocalHR of the employee's organisation, on row version 1.</summary>
    private async Task<HttpResponseMessage> ReconcileAsync(string employeeId, string entitlementType, int year)
    {
        var tokens = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = DevFallbackSigningKey,
            ExpirationMinutes = 60,
        });
        var token = tokens.GenerateToken(
            employeeId: "hr_s153_qa", name: "hr_s153_qa", role: StatsTidRoles.LocalHR,
            agreementCode: "AC", orgId: SettlementEmitterFixture.OrgId,
            scopes: new[] { new RoleScope(StatsTidRoles.LocalHR, SettlementEmitterFixture.OrgId, "ORG_ONLY") });

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var req = new HttpRequestMessage(HttpMethod.Post,
            $"/api/vacation-settlements/{employeeId}/{entitlementType}/{year}/reconcile-payout")
        {
            Content = JsonContent.Create(new { }),
        };
        req.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        return await client.SendAsync(req);
    }

    /// <summary>Every column of one settlement row, to show it is unchanged.</summary>
    private async Task<string> SettlementRowJsonAsync(string employeeId, string entitlementType, int year, int sequence)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT to_jsonb(v)::text FROM vacation_settlements v
            WHERE employee_id = @e AND entitlement_type = @t AND entitlement_year = @y AND sequence = @seq
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        cmd.Parameters.AddWithValue("t", entitlementType);
        cmd.Parameters.AddWithValue("y", year);
        cmd.Parameters.AddWithValue("seq", sequence);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // every caller in this class passes a literal; values travel as parameters.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }
}
