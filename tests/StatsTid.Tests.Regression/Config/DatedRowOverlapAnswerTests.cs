using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S157 TASK-15708 (K7, ruling 91): the Backend that <c>Program.cs</c> builds answers a write the database refuses with 23P01
/// with the shared 409, and the access log records that 409. The middleware's own behaviour is unit-tested in
/// <c>DatedRowOverlapMiddlewareTests</c>; this fact holds its place in the host's pipeline. The refusal is raised by a trigger in
/// the test's database, so the fact does not depend on which rules <c>init.sql</c> carries, nor on getting past the route's own
/// overlap check. Docker-gated: CI-pending, never locally green.
/// </summary>
[Trait("Category", "Docker")]
public sealed class DatedRowOverlapAnswerTests : CustomaryDayWriteTestBase
{
    /// <summary>In the message and the detail the trigger raises with; neither may reach the caller.</summary>
    private const string DatabaseText = "S157-DATABASE-TEXT";

    /// <summary>
    /// <b>Red conditions</b> (GUARD). The <c>UseMiddleware&lt;DatedRowOverlapMiddleware&gt;</c> line of <c>Program.cs</c> removed:
    /// the error leaves the pipeline, so the request throws or answers 500. The line moved above
    /// <c>AuditLoggingMiddleware</c>: the caller still gets the 409, and the <c>audit_log</c> row says 500 with the error's type.
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task ACreateTheDatabaseRefusesWith23P01_AnswersTheShared409_IsLoggedAs409_AndStoresNothing()
    {
        await ExecAsync(
            $"""
            CREATE FUNCTION s157_refuse_overlap() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION '{DatabaseText}' USING ERRCODE = '23P01',
                    CONSTRAINT = 'customary_days_single_no_overlap', DETAIL = 'Key (org_id)=({DatabaseText}) conflicts';
            END $$;
            CREATE TRIGGER s157_refuse_overlap BEFORE INSERT ON customary_days
                FOR EACH ROW EXECUTE FUNCTION s157_refuse_overlap();
            """);
        var before = await SnapshotAsync("STY01");

        using var response = await LocalAdmin().PostAsJsonAsync(
            "/api/config/STY01/customary-days", SingleDateBody("2026-12-24", "2026-07-01"));
        var text = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.Conflict, $"expected 409, got {(int)response.StatusCode}: {text}");
        var body = JsonSerializer.Deserialize<JsonElement>(text);
        Assert.Equal(new[] { "error", "message" }, body.EnumerateObject().Select(p => p.Name));
        Assert.Equal("dated_row_overlaps", body.GetProperty("error").GetString());
        Assert.Equal(
            "Perioden overlapper en anden, der er gemt i mellemtiden. Genindlæs, og prøv igen.",
            body.GetProperty("message").GetString());

        Assert.Equal(new[] { "409/failure/" }, await AccessLogOfTheCreateAsync());
        Assert.Equal(before, await SnapshotAsync("STY01"));
    }

    /// <summary>The <c>audit_log</c> rows of the create, each as <c>status/result/details</c>.</summary>
    private async Task<IReadOnlyList<string>> AccessLogOfTheCreateAsync()
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT http_status, result, details::text FROM audit_log
            WHERE http_method = 'POST' AND http_path = '/api/config/STY01/customary-days'
            """, conn);
        var rows = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add($"{reader.GetInt32(0)}/{reader.GetString(1)}/{(reader.IsDBNull(2) ? "" : reader.GetString(2))}");
        return rows;
    }
}
