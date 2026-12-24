using Npgsql;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// Makes project codes real for a test: inserts them as active projects of one organisation. A Skema save stores
/// hours only on an active project of the employee's current organisation (S155 K1), so every test that saves hours
/// on its own code seeds it here. Plain SQL, no host; a code the organisation already has is left as it is.
/// </summary>
internal static class ProjectSeed
{
    public static async Task EnsureAsync(string connectionString, string orgId, params string[] codes)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        foreach (var code in codes)
        {
            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO projects (org_id, project_code, project_name, created_by)
                VALUES (@org, @code, @code, 'TEST')
                ON CONFLICT (org_id, project_code) DO NOTHING
                """, conn);
            cmd.Parameters.AddWithValue("org", orgId);
            cmd.Parameters.AddWithValue("code", code);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
