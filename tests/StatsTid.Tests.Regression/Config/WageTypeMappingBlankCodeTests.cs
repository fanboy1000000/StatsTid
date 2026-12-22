using System.Net.Http.Headers;
using System.Net.Http.Json;
using Npgsql;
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
    /// The table refuses a blank code however it is written.
    /// <b>Red conditions.</b> Today the row is stored: <c>Assert.Throws() Failure: No exception was thrown</c>.
    /// </summary>
    [Theory]
    [Trait("S152", "RED")]
    [InlineData("")]
    [InlineData(" \t ")]
    public async Task Table_RefusesABlankCode(string wageType)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() =>
            SeedRowAsync(_fx.ConnectionString, NewTimeType("BLANKSQL"), Today, null, wageType: wageType));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("wage_type_mappings", refused.TableName);
    }

    /// <summary>
    /// A stored code cannot be blanked by SQL either.
    /// <b>Red conditions.</b> Today the update succeeds: <c>Assert.Throws() Failure: No exception was thrown</c>.
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task Table_RefusesBlankingAStoredCode()
    {
        var timeType = NewTimeType("BLANKUPD");
        await SeedRowAsync(_fx.ConnectionString, timeType, Today, null);
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "UPDATE wage_type_mappings SET wage_type = ' ' WHERE time_type = @tt", conn);
        cmd.Parameters.AddWithValue("tt", timeType);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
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
