using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Audit;

/// <summary>
/// S154 / TASK-15402 (QUAL-316, criteria C-7 and C-9, contract K3) — the audit page's date filter,
/// spoken to through <c>GET /api/admin/audit</c> only. <c>from</c> and <c>to</c> are
/// <c>yyyy-MM-dd</c> Danish calendar days: rows from the start of <c>from</c> (included) to the
/// start of the day after <c>to</c> (excluded). Rows are inserted by SQL with chosen instants, so
/// no test depends on the clock. Every expected instant is a hand-written UTC literal.
///
/// <para>One database for the class; each test makes its own organisation and filters on it, so
/// no test sees another's rows.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class AuditDateFilterTests : IClassFixture<AuditDateFilterTests.Fixture>
{
    private const string Mao = "S154DMAO";
    private const string SigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!";

    /// <summary>The smallest step a TIMESTAMPTZ column holds (one microsecond).</summary>
    private static readonly TimeSpan Microsecond = TimeSpan.FromTicks(10);

    private readonly Fixture _fx;

    public AuditDateFilterTests(Fixture fx) => _fx = fx;

    // ═══ C-7: the instants at the edges ═══

    /// <summary>
    /// A one-day range returns exactly the rows from that day's Danish midnight up to, not
    /// including, the next one. Days: 29 March (23 hours), 25 October (25 hours), an ordinary
    /// winter and summer day, and the first and last day the filter accepts.
    ///
    /// <para><b>Red conditions.</b> Today: <c>to</c> is read as the START of the day and compared
    /// with <c>&lt;=</c>, so "midday" and "last" are missing — <c>Assert.Equal() Failure:
    /// Collections differ</c>, expected <c>["first", "last", "midday"]</c>, actual
    /// <c>["first"]</c> on a Danish-time host and <c>[]</c> on a UTC host. Mutation M6
    /// (<c>&lt;=</c> at the new end) adds "after". Mutation M5 (end = start + 24 hours) drops
    /// "last" on 25 October and adds "after" on 29 March.</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData("2026-03-29", "2026-03-28T23:00:00Z", "2026-03-29T22:00:00Z")]
    [InlineData("2026-10-25", "2026-10-24T22:00:00Z", "2026-10-25T23:00:00Z")]
    [InlineData("2026-02-10", "2026-02-09T23:00:00Z", "2026-02-10T23:00:00Z")]
    [InlineData("2026-06-10", "2026-06-09T22:00:00Z", "2026-06-10T22:00:00Z")]
    [InlineData("2000-01-01", "1999-12-31T23:00:00Z", "2000-01-01T23:00:00Z")]
    [InlineData("2100-12-31", "2100-12-30T23:00:00Z", "2100-12-31T23:00:00Z")]
    public async Task OneDayRange_ReturnsExactlyThatDanishDay(string day, string startUtc, string endUtc)
    {
        var (start, end) = (Utc(startUtc), Utc(endUtc));
        var org = await _fx.NewOrganisationAsync();
        await _fx.InsertRowAsync(org, "before", start - Microsecond);
        await _fx.InsertRowAsync(org, "first", start);
        await _fx.InsertRowAsync(org, "midday", start + TimeSpan.FromHours(12));
        await _fx.InsertRowAsync(org, "last", end - Microsecond);
        await _fx.InsertRowAsync(org, "after", end);

        await AssertRowsAsync(org, $"from={day}&to={day}", "first", "last", "midday");
    }

    /// <summary>
    /// A range over three days, with the short day (29 March) in the middle: from the first day's
    /// Danish midnight up to, not including, the one after the last day.
    /// <para><b>Red conditions (GUARD).</b> Mutation: take either end from the other end's date;
    /// "first" or "last" is missing.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "GUARD")]
    public async Task RangeOverSeveralDays_HoldsBothEndDays()
    {
        var (start, end) = (Utc("2026-03-27T23:00:00Z"), Utc("2026-03-30T22:00:00Z"));
        var org = await _fx.NewOrganisationAsync();
        await _fx.InsertRowAsync(org, "before", start - Microsecond);
        await _fx.InsertRowAsync(org, "first", start);
        await _fx.InsertRowAsync(org, "last", end - Microsecond);
        await _fx.InsertRowAsync(org, "after", end);

        await AssertRowsAsync(org, "from=2026-03-28&to=2026-03-30", "first", "last");
    }

    /// <summary>
    /// Only <c>from</c>: everything from that day's Danish midnight on, with no upper bound.
    ///
    /// <para><b>Red conditions.</b> Today's colour depends on the host's time zone, because the
    /// date is read as a local midnight. UTC host (CI): "first" is missing —
    /// <c>Collections differ</c>, expected <c>["first", "later"]</c>, actual <c>["later"]</c>.
    /// Danish-time host: passes. Mutation: <c>&gt;</c> in place of <c>&gt;=</c> drops "first".</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData("2026-03-29", "2026-03-28T23:00:00Z")]
    [InlineData("2026-10-25", "2026-10-24T22:00:00Z")]
    [InlineData("2026-06-10", "2026-06-09T22:00:00Z")]
    public async Task OnlyFrom_StartsAtDanishMidnight(string day, string startUtc)
    {
        var start = Utc(startUtc);
        var org = await _fx.NewOrganisationAsync();
        await _fx.InsertRowAsync(org, "before", start - Microsecond);
        await _fx.InsertRowAsync(org, "first", start);
        await _fx.InsertRowAsync(org, "later", start + TimeSpan.FromDays(60));

        await AssertRowsAsync(org, $"from={day}", "first", "later");
    }

    /// <summary>
    /// Only <c>to</c>: everything up to, not including, the Danish midnight after that day.
    ///
    /// <para><b>Red conditions.</b> Today "last" is missing — <c>Collections differ</c>, expected
    /// <c>["earlier", "last"]</c>, actual <c>["earlier"]</c>. Mutation M6 adds "after".</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData("2026-03-29", "2026-03-29T22:00:00Z")]
    [InlineData("2026-10-25", "2026-10-25T23:00:00Z")]
    [InlineData("2026-06-10", "2026-06-10T22:00:00Z")]
    public async Task OnlyTo_EndsBeforeTheNextDanishMidnight(string day, string endUtc)
    {
        var end = Utc(endUtc);
        var org = await _fx.NewOrganisationAsync();
        await _fx.InsertRowAsync(org, "earlier", end - TimeSpan.FromDays(60));
        await _fx.InsertRowAsync(org, "last", end - Microsecond);
        await _fx.InsertRowAsync(org, "after", end);

        await AssertRowsAsync(org, $"to={day}", "earlier", "last");
    }

    // ═══ C-9: what is refused ═══

    /// <summary>
    /// A date that is not <c>yyyy-MM-dd</c> answers 400 with <c>{ error }</c>, for either end.
    ///
    /// <para><b>Red conditions.</b> Today the value is ignored or read loosely and the answer is
    /// 200 — <c>Assert.Equal() Failure</c>: Expected BadRequest, Actual OK.</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData("from=31-12-2026")]
    [InlineData("to=31-12-2026")]
    [InlineData("from=abc")]
    [InlineData("to=abc")]
    [InlineData("from=2026-02-30")]
    [InlineData("to=2026-02-30")]
    [InlineData("from=2026-3-9")]
    [InlineData("to=2026-03-09T12:00:00Z")]
    [InlineData("from=")]
    [InlineData("to=")]
    public async Task UnreadableDate_Is400(string query) => await AssertRefusedAsync(query);

    /// <summary>
    /// A date outside 2000-01-01 to 2100-12-31 answers 400 (the accepted edges are cases of
    /// <see cref="OneDayRange_ReturnsExactlyThatDanishDay"/>).
    ///
    /// <para><b>Red conditions.</b> Today: Expected BadRequest, Actual OK. Mutation: no upper
    /// bound makes <c>to=9999-12-31</c> fail on the day after it.</para>
    /// </summary>
    [Theory]
    [Trait("S154", "RED")]
    [InlineData("from=1999-12-31")]
    [InlineData("to=1999-12-31")]
    [InlineData("from=2101-01-01")]
    [InlineData("to=2101-01-01")]
    [InlineData("from=9999-12-31")]
    [InlineData("to=9999-12-31")]
    public async Task DateOutsideTheAcceptedYears_Is400(string query) => await AssertRefusedAsync(query);

    /// <summary>
    /// A <c>from</c> after the <c>to</c> answers 400 (the same day twice is a valid range, pinned
    /// by the one-day cases).
    ///
    /// <para><b>Red conditions.</b> Today: Expected BadRequest, Actual OK.</para>
    /// </summary>
    [Fact]
    [Trait("S154", "RED")]
    public async Task FromAfterTo_Is400() => await AssertRefusedAsync("from=2026-06-11&to=2026-06-10");

    /// <summary>
    /// The access check comes first: a person whose HR role gives no organisation is refused 403
    /// whatever the dates look like. The person has the HR role on the token (so the route's
    /// policy lets them through) and only a leader scope.
    ///
    /// <para><b>Red conditions.</b> Passes today. Mutation: reading the dates before the
    /// <c>Forbid</c> answers 400 — Expected Forbidden, Actual BadRequest.</para>
    /// </summary>
    [Theory]
    [Trait("S154", "GUARD")]
    [InlineData("from=abc")]
    [InlineData("from=2026-06-11&to=2026-06-10")]
    [InlineData("to=9999-12-31")]
    public async Task WithoutAccess_ABadDateIsStill403(string query)
    {
        var org = await _fx.NewOrganisationAsync();

        using var outsider = _fx.Client(org, scopeRole: StatsTidRoles.LocalLeader);
        using var refused = await outsider.GetAsync($"/api/admin/audit?{query}");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        // Control: the same route answers somebody who does have access.
        using var hr = _fx.Client(org);
        using var allowed = await hr.GetAsync($"/api/admin/audit?targetOrgId={org}");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    // ── Support ──

    private static DateTimeOffset Utc(string instant) =>
        DateTimeOffset.ParseExact(instant, "yyyy-MM-dd'T'HH:mm:ss'Z'",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal);

    private async Task AssertRowsAsync(string org, string query, params string[] expected)
    {
        using var client = _fx.Client(org);
        using var response = await client.GetAsync($"/api/admin/audit?targetOrgId={org}&{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var labels = body.RootElement.GetProperty("rows").EnumerateArray()
            .Select(r => r.GetProperty("targetResourceId").GetString()!)
            .OrderBy(l => l, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected, labels);
        Assert.Equal(expected.Length, body.RootElement.GetProperty("totalCount").GetInt64());
    }

    private async Task AssertRefusedAsync(string query)
    {
        var org = await _fx.NewOrganisationAsync();
        using var client = _fx.Client(org);
        using var response = await client.GetAsync($"/api/admin/audit?{query}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("error").GetString()));
    }

    public sealed class Fixture : IAsyncLifetime
    {
        private TestFixtures.DockerHarness _harness = null!;
        private StatsTidWebApplicationFactory _factory = null!;
        private int _organisations;

        public async Task InitializeAsync()
        {
            _harness = await TestFixtures.DockerHarness.StartAsync();
            await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
            _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString);
            _ = _factory.CreateClient();

            await ExecuteAsync(
                """
                INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version)
                VALUES ('S154DMAO', 'S154 Datofilter Ministerie', 'MAO', NULL, '/S154DMAO/', 'AC', 'OK24')
                """);
        }

        public async Task DisposeAsync()
        {
            _factory?.Dispose();
            if (_harness is not null)
                await _harness.DisposeAsync();
        }

        public async Task<string> NewOrganisationAsync()
        {
            var org = $"S154D{Interlocked.Increment(ref _organisations):000}";
            await ExecuteAsync(
                """
                INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version)
                VALUES (@org, @org, 'ORGANISATION', @mao, '/' || @mao || '/' || @org || '/', 'HK', 'OK24')
                """,
                ("org", org), ("mao", Mao));
            return org;
        }

        public Task InsertRowAsync(string org, string label, DateTimeOffset occurredAt) => ExecuteAsync(
            """
            INSERT INTO audit_projection (event_id, outbox_id, event_type, visibility_scope,
                                          target_org_id, target_resource_id, occurred_at, details)
            VALUES (gen_random_uuid(), 1, 'DateFilterProbe', 'TENANT_TARGETED', @org, @label, @at, '{}'::jsonb)
            """,
            ("org", org), ("label", label), ("at", occurredAt));

        /// <summary>A token with the HR role whose one scope over <paramref name="org"/> carries
        /// <paramref name="scopeRole"/> (LocalHR unless a test says otherwise).</summary>
        public HttpClient Client(string org, string scopeRole = StatsTidRoles.LocalHR)
        {
            var client = _factory.CreateClient();
            var tokens = new JwtTokenService(new JwtSettings
            {
                Issuer = "statstid",
                Audience = "statstid",
                SigningKey = SigningKey,
                ExpirationMinutes = 60,
            });
            var actor = $"hr_{org}";
            var token = tokens.GenerateToken(
                employeeId: actor, name: actor, role: StatsTidRoles.LocalHR,
                agreementCode: "HK", orgId: org,
                scopes: new[] { new RoleScope(scopeRole, org, "ORG_ONLY") });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
        {
            await using var conn = new NpgsqlConnection(_harness.ConnectionString);
            await conn.OpenAsync();
            // CA2100: every caller passes a literal of this class; values travel as parameters.
#pragma warning disable CA2100
            await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
            foreach (var (name, value) in parameters)
                cmd.Parameters.AddWithValue(name, value);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
