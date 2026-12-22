using System.Net.Http.Json;
using Npgsql;

namespace StatsTid.Tests.Regression;

/// <summary>
/// Approve, reject and reopen name the version of the month the caller saw (<c>If-Match</c>, ADR-019; QUAL-309).
/// Tests that are about something else act as someone who has just loaded the month: the version is read from the
/// database when the action is sent. Tests about the version itself set the header by hand
/// (<see cref="Approval.MonthVersionTestBase"/>).
/// </summary>
internal static class MonthVersionHeader
{
    /// <summary>The month's version in the database now; fails when there is no such month.</summary>
    public static async Task<long> CurrentAsync(string connectionString, Guid periodId)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT version FROM approval_periods WHERE period_id = @id", conn);
        cmd.Parameters.AddWithValue("id", periodId);
        return Assert.IsType<long>(await cmd.ExecuteScalarAsync());
    }

    /// <summary>Posts <paramref name="action"/> (approve, reject or reopen) with the month's current version.</summary>
    public static async Task<HttpResponseMessage> PostMonthActionAsync(
        this HttpClient client, string connectionString, Guid periodId, string action, object? body = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/approval/{periodId}/{action}");
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType());
        request.Headers.Add("If-Match", $"\"{await CurrentAsync(connectionString, periodId)}\"");
        return await client.SendAsync(request);
    }
}
