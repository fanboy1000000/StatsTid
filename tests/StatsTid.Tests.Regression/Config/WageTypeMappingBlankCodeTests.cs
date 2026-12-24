using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Tests.Regression.Hosting;
using static StatsTid.Tests.Regression.Config.GapFill;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S152 / TASK-15222 (ruling 36) — a mapping must name a pay code. An empty or blank <c>wageType</c> would be exported to
/// payroll as if it were a code, so create and change refuse it with 422 <c>wage_type_missing</c>, writing nothing, and the
/// table itself refuses it. (The fill's own case is in <see cref="WageTypeMappingGapFillTests"/>.) Docker-gated, CI-pending.
/// </summary>
[Trait("Category", "Docker")]
public sealed class WageTypeMappingBlankCodeTests : IClassFixture<GapFillHostFixture>
{
    private static readonly DateOnly Today = GapFillHostFixture.Today;

    private readonly GapFillHostFixture _fx;

    public WageTypeMappingBlankCodeTests(GapFillHostFixture fixture) => _fx = fixture;

    /// <summary>
    /// <b>Red conditions.</b> Today the blank code is stored: "expected 422, got 201".
    /// </summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("\t")]
    public async Task Create_WithABlankCode_Is422_AndWritesNothing(string wageType)
    {
        var timeType = NewTimeType("BLANKNEW");

        var response = await _fx.Client.PostAsJsonAsync(CreateRoute, Body(timeType, wageType));

        await AssertMissingCodeAsync(response);
        Assert.Empty(await RowsAsync(_fx.ConnectionString, timeType));
        await AssertNoRecordAsync(timeType);
    }

    /// <summary>
    /// A same-day change (in place) and a later change (a new row) are both refused.
    /// <b>Red conditions.</b> Today the blank code is stored: "expected 422, got 200".
    /// </summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData("", 0)]
    [InlineData("  ", -30)]
    public async Task Change_ToABlankCode_Is422_AndWritesNothing(string wageType, int rowStartsDaysFromToday)
    {
        var timeType = NewTimeType("BLANKEDIT");
        await SeedRowAsync(_fx.ConnectionString, timeType, Today.AddDays(rowStartsDaysFromToday), null);
        var before = await RowsAsync(_fx.ConnectionString, timeType);

        using var request = new HttpRequestMessage(HttpMethod.Put, CreateRoute)
        {
            Content = JsonContent.Create(Body(timeType, wageType)),
        };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue("\"1\""));
        var response = await _fx.Client.SendAsync(request);

        await AssertMissingCodeAsync(response);
        Assert.Equal(before, await RowsAsync(_fx.ConnectionString, timeType));
        await AssertNoRecordAsync(timeType);
    }

    /// <summary>
    /// The table refuses a blank code however it is written. Like the next test it runs on a database built from
    /// <c>init.sql</c> alone: the harness creates its own copy of the table first, and that copy has no CHECK.
    /// <b>Red conditions.</b> Remove the CHECK from <c>init.sql</c>: the row is stored,
    /// <c>Assert.Throws() Failure: No exception was thrown</c>.
    /// </summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData("")]
    [InlineData(" \t ")]
    public async Task Table_RefusesABlankCode(string wageType)
    {
        var initSqlOnly = await CreateInitSqlDatabaseAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() =>
            SeedRowAsync(initSqlOnly, NewTimeType("BLANKSQL"), Today, null, wageType: wageType));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("wage_type_mappings", refused.TableName);
    }

    /// <summary>
    /// A stored code cannot be blanked by SQL either.
    /// <b>Red conditions.</b> Remove the CHECK from <c>init.sql</c>: the update succeeds,
    /// <c>Assert.Throws() Failure: No exception was thrown</c>.
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Table_RefusesBlankingAStoredCode()
    {
        var timeType = NewTimeType("BLANKUPD");
        var initSqlOnly = await CreateInitSqlDatabaseAsync();
        await SeedRowAsync(initSqlOnly, timeType, Today, null);
        await using var conn = new NpgsqlConnection(initSqlOnly);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE wage_type_mappings SET wage_type = ' ' WHERE time_type = @tt", conn);
        cmd.Parameters.AddWithValue("tt", timeType);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("wage_type_mappings", refused.TableName);
    }

    // ── S156 / B-23: a mapping's three lookup keys ──

    private const string KeyMissingText = "Angiv tidstype, overenskomst og OK-version. Felterne må ikke være tomme.";
    private const string PostRoute = "POST", PutRoute = "PUT", FillRoute = "GAPFILL";

    /// <summary>Every route, key and way of being blank (<c>null</c> is an explicit JSON null).</summary>
    public static TheoryData<string, string, string?> BlankKeys()
    {
        var data = new TheoryData<string, string, string?>();
        foreach (var route in new[] { PostRoute, PutRoute, FillRoute })
            foreach (var key in new[] { "timeType", "agreementCode", "okVersion" })
                foreach (var value in new[] { null, "", "   " })
                    data.Add(route, key, value);
        return data;
    }

    /// <summary>
    /// B-23 (K3 "Payroll code"): a time type, agreement or OK version that is null, empty or only spaces is refused with 422
    /// <c>mapping_key_missing</c> on create, change and gap-fill, and nothing is stored: no mapping row, event, audit row or
    /// audit projection. Each case uses its own position, so a blank key stored by one case cannot collide with the next.
    /// <para><b>Red conditions</b> (today's answer). POST and GAPFILL with "" or spaces: "expected 422, got 201". PUT with ""
    /// or spaces: "expected 422, got 404" (no row has that key). All three routes with null: "expected 422, got 500" (the
    /// null reaches the write lock as a parameter without a value).</para>
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [MemberData(nameof(BlankKeys))]
    public async Task ABlankKey_Is422_AndStoresNothing(string route, string key, string? value)
    {
        var body = KeyBody(route);
        body[key] = value;
        var before = await StoredAsync();

        var (status, text) = await SendAsync(route, body, ifMatch: true);

        Assert.True(status == 422, $"expected 422, got {status}: {text}");
        using var json = JsonDocument.Parse(text);
        Assert.Equal("mapping_key_missing", json.RootElement.GetProperty("error").GetString());
        Assert.Equal(KeyMissingText, json.RootElement.GetProperty("message").GetString());
        Assert.Equal(before, await StoredAsync());
    }

    /// <summary>
    /// K3: the key check comes before the 428, so a change without If-Match and with a blank key is told about the key.
    /// <para><b>Red conditions.</b> Today: "expected 422, got 428".</para>
    /// </summary>
    [Fact]
    [Trait("S156", "RED")]
    public async Task Change_WithABlankKey_AndNoIfMatch_Is422_NotPreconditionRequired()
    {
        var body = KeyBody(PutRoute);
        body["timeType"] = "";

        var (status, text) = await SendAsync(PutRoute, body, ifMatch: false);

        Assert.True(status == 422, $"expected 422, got {status}: {text}");
        using var json = JsonDocument.Parse(text);
        Assert.Equal("mapping_key_missing", json.RootElement.GetProperty("error").GetString());
    }

    /// <summary>
    /// K3: the key check comes after the 422 for dates. A date of tomorrow (a gap-fill starting today) with a blank key is
    /// answered about the date.
    /// <para><b>Red conditions</b> (GUARD, passes today). Mutation: move the blank-key check above the date check; the
    /// <c>error</c> becomes <c>mapping_key_missing</c>.</para>
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData(PostRoute, "effective_from must equal today (same-day-only edits permitted in S29)")]
    [InlineData(PutRoute, "effective_from must equal today (same-day-only edits permitted in S29)")]
    [InlineData(FillRoute, "gap_fill_dates_invalid")]
    public async Task AWrongDate_IsAnsweredBeforeABlankKey(string route, string dateError)
    {
        var body = KeyBody(route);
        body["timeType"] = "";
        body["effectiveFrom"] = Iso(route == FillRoute ? Today : Today.AddDays(1));

        var (status, text) = await SendAsync(route, body, ifMatch: true);

        Assert.True(status == 422, $"expected 422, got {status}: {text}");
        using var json = JsonDocument.Parse(text);
        Assert.Equal(dateError, json.RootElement.GetProperty("error").GetString());
    }

    /// <summary>A body that the route accepts, with keys and a position no other test uses.</summary>
    private static Dictionary<string, object?> KeyBody(string route)
    {
        var body = FillBody(NewTimeType("KEY"), Today.AddDays(-30), Today.AddDays(-20), position: NewTimeType("POS"));
        if (route != FillRoute)
        {
            body.Remove("effectiveFrom");
            body.Remove("effectiveTo");
        }
        return body;
    }

    /// <summary>A test host hands an unhandled error to the caller as an exception or as a 500; both read as 500 here.</summary>
    private async Task<(int Status, string Text)> SendAsync(string route, Dictionary<string, object?> body, bool ifMatch)
    {
        using var request = new HttpRequestMessage(
            route == PutRoute ? HttpMethod.Put : HttpMethod.Post,
            route == FillRoute ? GapFill.Route : CreateRoute)
        {
            Content = JsonContent.Create(body),
        };
        if (route == PutRoute && ifMatch)
            request.Headers.IfMatch.Add(new EntityTagHeaderValue("\"1\""));
        try
        {
            using var response = await _fx.Client.SendAsync(request);
            return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
        }
        catch (Exception ex)
        {
            return (500, ex.ToString());
        }
    }

    /// <summary>Everything a write of a mapping leaves behind, in the whole database.</summary>
    private async Task<IReadOnlyList<string>> StoredAsync()
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT 'mapping ' || to_jsonb(m)::text FROM wage_type_mappings m
            UNION ALL
            SELECT 'event ' || o.event_id || ' ' || o.event_payload::text
            FROM outbox_events o WHERE o.event_type LIKE 'WageTypeMapping%'
            UNION ALL
            SELECT 'audit ' || to_jsonb(a)::text FROM wage_type_mapping_audit a
            UNION ALL
            SELECT 'projection ' || to_jsonb(p)::text FROM audit_projection p WHERE p.event_type LIKE 'WageTypeMapping%'
            ORDER BY 1
            """, conn);
        var lines = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            lines.Add(reader.GetString(0));
        return lines;
    }

    /// <summary>A new database on the fixture's server, built from <c>init.sql</c> alone.</summary>
    private async Task<string> CreateInitSqlDatabaseAsync()
    {
        var name = "wtm_init_" + Guid.NewGuid().ToString("N")[..8];
        await using (var admin = new NpgsqlConnection(_fx.ConnectionString))
        {
            await admin.OpenAsync();
            // CA2100-justified (QUAL-073 ratchet): the name is generated here; an identifier cannot be a parameter.
#pragma warning disable CA2100
            await using var cmd = new NpgsqlCommand("CREATE DATABASE " + name, admin);
#pragma warning restore CA2100
            await cmd.ExecuteNonQueryAsync();
        }

        var connectionString = new NpgsqlConnectionStringBuilder(_fx.ConnectionString) { Database = name }.ConnectionString;
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(connectionString);
        return connectionString;
    }

    private static object Body(string timeType, string wageType) => new
    {
        timeType,
        wageType,
        okVersion = Ok,
        agreementCode = Agreement,
        position = "",
    };

    private static async Task AssertMissingCodeAsync(HttpResponseMessage response)
    {
        await AssertStatusAsync(422, response);
        var json = await JsonAsync(response);
        Assert.Equal("wage_type_missing", json.GetProperty("error").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("message").GetString()));
    }

    private async Task AssertNoRecordAsync(string timeType)
    {
        Assert.Equal(0L, await EventCountAsync(_fx.ConnectionString, timeType));
        Assert.Equal(0L, await AuditCountAsync(_fx.ConnectionString, timeType));
    }
}
