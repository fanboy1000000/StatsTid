using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.Organisation;
using StatsTid.Tests.Regression.Overtime;
using StatsTid.Tests.Regression.Security;

namespace StatsTid.Tests.Regression.Worklist;

/// <summary>
/// S153 / TASK-15320 (QUAL-352; owner ruling OQ-2 = B) — nobody records their own exported month as corrected on HR's
/// worklist, and a caller whose sign-in carries no id records nobody's. <c>RECALCULATED</c> and <c>HANDLED_MANUALLY</c>
/// both say that a payroll correction was carried out, which <c>POST /api/payroll/recalculate</c> refuses for the same
/// caller. <c>DISMISSED</c>, and every resolution of a settled year, stay as they were.
/// Docker-gated. One host for the class; every case seeds its own person and row.
/// </summary>
[Trait("Category", "Docker")]
public sealed class BackdateWorklistOwnMonthTests : IClassFixture<DepartedSelfHostFixture>
{
    private const string DevFallbackSigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";
    private const string Org = "STY01";
    private const string OtherOrg = "STY02";
    private const string OtherAdmin = "s153_other_admin";
    private const string OwnMonthReason = "An employee cannot correct their own month";
    private const string NoIdReason = "The caller could not be identified";

    /// <summary>Resolution, version, resolver, resolve events, audit rows: of a row nobody has resolved.</summary>
    private const string Untouched = "open|1|-|0|0";

    private readonly DepartedSelfHostFixture _fx;

    public BackdateWorklistOwnMonthTests(DepartedSelfHostFixture fixture) => _fx = fixture;

    /// <summary>
    /// A GlobalAdmin closes their own exported month as corrected: 403, and the row, the events and the audit rows are untouched.
    /// <para><b>Red conditions</b> (RED): today 200, so "expected 403, got 200" fails.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData("RECALCULATED")]
    [InlineData("HANDLED_MANUALLY")]
    public async Task OwnMonth_AsCorrected_Is403_NothingWritten(string resolution)
    {
        var self = await TransferWriteTests.SeedPersonAsync(_fx.ConnectionString, Org);
        var row = await SeedExportedMonthAsync(self);

        var response = await ResolveAsync(SignIn(self), row, resolution);

        AssertRefused(response, OwnMonthReason);
        Assert.Equal(Untouched, await StateAsync(self, row));
    }

    /// <summary>
    /// A sign-in without an id (no claim, empty, blank) closes somebody's exported month as corrected: 403, nothing written.
    /// <para><b>Red conditions</b> (RED): today 200, recorded as resolved by "unknown" (or by the empty id), so "expected
    /// 403, got 200" fails. Mutation: test the id with <c>IsNullOrEmpty</c>: the blank cases answer 200.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData("null", "RECALCULATED")]
    [InlineData("null", "HANDLED_MANUALLY")]
    [InlineData("empty", "RECALCULATED")]
    [InlineData("empty", "HANDLED_MANUALLY")]
    [InlineData("blank", "RECALCULATED")]
    [InlineData("blank", "HANDLED_MANUALLY")]
    public async Task CallerWithoutId_AsCorrected_Is403_NothingWritten(string id, string resolution)
    {
        var employee = await TransferWriteTests.SeedPersonAsync(_fx.ConnectionString, Org);
        var row = await SeedExportedMonthAsync(employee);

        var response = await ResolveAsync(SignInWithoutId(id), row, resolution);

        AssertRefused(response, NoIdReason);
        Assert.Equal(Untouched, await StateAsync(employee, row));
    }

    /// <summary>
    /// One's own month that is already resolved: 403, not the 409 that tells how it was resolved.
    /// <para><b>Red conditions</b> (RED): today 409, so "expected 403, got 409" fails. Mutation: put the check after the
    /// already-resolved answer.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task OwnMonth_AlreadyResolved_Is403_Not409()
    {
        var self = await TransferWriteTests.SeedPersonAsync(_fx.ConnectionString, Org);
        var row = await SeedExportedMonthAsync(self);
        var first = await ResolveAsync(SignIn(OtherAdmin), row, "DISMISSED");
        Assert.True(first.Status == HttpStatusCode.OK, first.Json);

        var response = await ResolveAsync(SignIn(self), row, "RECALCULATED");

        AssertRefused(response, OwnMonthReason);
    }

    /// <summary>
    /// Both refusals write one WARNING with the clause the payroll route uses, <c>own-month-correction</c>.
    /// <para><b>Red conditions</b> (RED): today 200, so "expected 403, got 200" fails. Mutation: drop the log line.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "RED")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refusal_IsLoggedAsAWarning_WithItsClause(bool ownMonth)
    {
        var employee = await TransferWriteTests.SeedPersonAsync(_fx.ConnectionString, Org);
        var row = await SeedExportedMonthAsync(employee);
        var logs = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        await using var host = _fx.Factory.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(logs)));

        var response = await ResolveAsync(ownMonth ? SignIn(employee) : SignInWithoutId("null"), row, "RECALCULATED", host);

        AssertRefused(response, ownMonth ? OwnMonthReason : NoIdReason);
        var line = Assert.Single(logs.Snapshot(), l => l.Message.Contains("own-month-correction", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, line.Level);
        if (ownMonth)
            Assert.Contains(employee, line.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Another GlobalAdmin closes the same kind of row as corrected: 200, one event and one audit row.
    /// <para><b>Kind GUARD</b> (holds today). Mutation: refuse every GlobalAdmin.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "GUARD")]
    [InlineData("RECALCULATED")]
    [InlineData("HANDLED_MANUALLY")]
    public async Task AnotherAdministrator_AsCorrected_200(string resolution)
    {
        var employee = await TransferWriteTests.SeedPersonAsync(_fx.ConnectionString, Org);
        var row = await SeedExportedMonthAsync(employee);

        var response = await ResolveAsync(SignIn(OtherAdmin), row, resolution);

        Assert.True(response.Status == HttpStatusCode.OK, $"expected 200, got {(int)response.Status}: {response.Json}");
        Assert.Equal($"{resolution}|2|{OtherAdmin}|1|1", await StateAsync(employee, row));
    }

    /// <summary>
    /// What the rule leaves alone: dismissing an exported month, one's own or without an id, and every resolution of a
    /// settled year, for the same two callers.
    /// <para><b>Kind GUARD</b> (holds today). Mutations: refuse whatever the resolution (the dismissals answer 403);
    /// refuse whatever the row's kind (the settled years answer 403).</para>
    /// </summary>
    [Theory]
    [Trait("S153", "GUARD")]
    [InlineData("self", "EXPORTED_MONTH", "DISMISSED")] // holds today's behaviour, not a decision: the owner has not ruled on it
    [InlineData("null", "EXPORTED_MONTH", "DISMISSED")]
    [InlineData("self", "SETTLED_YEAR", "RECALCULATED")]
    [InlineData("self", "SETTLED_YEAR", "HANDLED_MANUALLY")]
    [InlineData("self", "SETTLED_YEAR", "DISMISSED")]
    [InlineData("null", "SETTLED_YEAR", "RECALCULATED")]
    [InlineData("null", "SETTLED_YEAR", "HANDLED_MANUALLY")]
    [InlineData("null", "SETTLED_YEAR", "DISMISSED")]
    public async Task DismissalsAndSettledYears_StayAsToday_200(string caller, string kind, string resolution)
    {
        var employee = await TransferWriteTests.SeedPersonAsync(_fx.ConnectionString, Org);
        var row = kind == "EXPORTED_MONTH" ? await SeedExportedMonthAsync(employee) : await SeedSettledYearAsync(employee);

        var response = await ResolveAsync(caller == "self" ? SignIn(employee) : SignInWithoutId(caller), row, resolution);

        Assert.True(response.Status == HttpStatusCode.OK, $"expected 200, got {(int)response.Status}: {response.Json}");
        Assert.Equal($"{resolution}|2|{(caller == "self" ? employee : "unknown")}|1|1", await StateAsync(employee, row));
    }

    /// <summary>
    /// The scope check answers first: a GlobalAdmin role whose scope is another organisation gets the scope refusal on
    /// their own month.
    /// <para><b>Kind GUARD</b> (holds today). Mutation: put the own-month check before the scope check.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GUARD")]
    public async Task OwnMonth_OutsideTheScope_GetsTheScopeRefusal()
    {
        var self = await TransferWriteTests.SeedPersonAsync(_fx.ConnectionString, Org);
        var row = await SeedExportedMonthAsync(self);

        var response = await ResolveAsync(SignIn(self, new RoleScope(StatsTidRoles.GlobalAdmin, OtherOrg, "ORG_ONLY")), row, "RECALCULATED");

        AssertRefused(response, "Actor scope does not cover target organization");
        Assert.Equal(Untouched, await StateAsync(self, row));
    }

    // ── seeding and reading ──

    private async Task<Guid> SeedExportedMonthAsync(string employeeId)
    {
        var id = Guid.NewGuid();
        await S120ContractAssert.ExecAsync(_fx.ConnectionString,
            """
            INSERT INTO hr_backdate_worklist (worklist_id, employee_id, kind, year, month, export_id, triggers, created_by)
            VALUES (@id, @e, 'EXPORTED_MONTH', 2026, 3, @x, @t::jsonb, 'hr01')
            """, ("id", id), ("e", employeeId), ("x", Guid.NewGuid()),
            ("t", """[{"kind":"PROFILE_CHANGE","eventId":"11111111-1111-1111-1111-111111111111","effectiveFrom":"2026-03-10","appendedAt":"2026-09-03T08:00:00+00:00","actorId":"hr01","baselineContentHash":"h1"}]"""));
        return id;
    }

    private async Task<Guid> SeedSettledYearAsync(string employeeId)
    {
        var id = Guid.NewGuid();
        await S120ContractAssert.ExecAsync(_fx.ConnectionString,
            """
            INSERT INTO hr_backdate_worklist (worklist_id, employee_id, kind, entitlement_type, entitlement_year, triggers, created_by)
            VALUES (@id, @e, 'SETTLED_YEAR', 'VACATION', 2025, @t::jsonb, 'hr01')
            """, ("id", id), ("e", employeeId),
            ("t", """[{"kind":"AGREEMENT_CODE_CHANGE","eventId":"11111111-1111-1111-1111-111111111111","effectiveFrom":"2026-03-10","appendedAt":"2026-11-09T08:00:00+00:00","actorId":"hr01","baselineSettlementSequence":1,"baselineSettlementState":"SETTLED"}]"""));
        return id;
    }

    private async Task<string?> StateAsync(string employeeId, Guid row) => await TransferWriteTests.ScalarStringAsync(_fx.ConnectionString,
        """
        SELECT COALESCE(resolution, 'open') || '|' || version || '|' || COALESCE(resolved_by, '-')
            || '|' || (SELECT COUNT(*) FROM outbox_events WHERE stream_id = 'employee-' || @e AND event_type = 'BackdateWorklistRowResolved')
            || '|' || (SELECT COUNT(*) FROM audit_projection WHERE target_resource_id = @e AND event_type = 'BackdateWorklistRowResolved')
        FROM hr_backdate_worklist WHERE worklist_id = @id
        """, ("e", employeeId), ("id", row));

    // ── calling ──

    private async Task<(HttpStatusCode Status, string Json)> ResolveAsync(
        string bearer, Guid row, string resolution, WebApplicationFactory<Program>? host = null)
    {
        using var client = (host ?? _fx.Factory).CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/hr/backdate-worklist/{row}/resolve")
        {
            Content = JsonContent.Create(new { resolution, reason = "S153 own-month pin" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        request.Headers.IfMatch.Add(new EntityTagHeaderValue("\"1\""));
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static void AssertRefused((HttpStatusCode Status, string Json) response, string reason)
    {
        Assert.True(response.Status == HttpStatusCode.Forbidden, $"expected 403, got {(int)response.Status}: {response.Json}");
        using var doc = JsonDocument.Parse(response.Json);
        Assert.Equal("Access denied", doc.RootElement.GetProperty("error").GetString());
        Assert.Equal(reason, doc.RootElement.GetProperty("reason").GetString());
        Assert.Equal(2, doc.RootElement.EnumerateObject().Count());
    }

    private static JwtSettings Settings() => new()
    {
        Issuer = "statstid", Audience = "statstid", SigningKey = DevFallbackSigningKey, ExpirationMinutes = 60,
    };

    private static string SignIn(string id, RoleScope? scope = null) => new JwtTokenService(Settings()).GenerateToken(
        employeeId: id, name: "caller", role: StatsTidRoles.GlobalAdmin, agreementCode: "AC",
        scopes: new[] { scope ?? new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") });

    /// <summary>A GlobalAdmin whose sign-in gives no id: <c>null</c> (none of the id claims), <c>empty</c> or <c>blank</c> (a
    /// <c>sub</c> of "" or spaces). <c>JwtTokenService</c> always writes an id, so the token is made here.</summary>
    private static string SignInWithoutId(string kind)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Name, "caller"),
            new(StatsTidClaims.Role, StatsTidRoles.GlobalAdmin),
            new(StatsTidClaims.Scopes,
                JsonSerializer.Serialize(new[] { new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL") }),
                JsonClaimValueTypes.JsonArray),
        };
        if (kind != "null")
            claims.Add(new Claim(JwtRegisteredClaimNames.Sub, kind == "empty" ? "" : "   "));

        var settings = Settings();
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: settings.Issuer, audience: settings.Audience, claims: claims,
            expires: DateTime.UtcNow.AddMinutes(60),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)), SecurityAlgorithms.HmacSha256)));
    }
}
