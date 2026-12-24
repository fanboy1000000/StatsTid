using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// S155 / TASK-15502-T (QUAL-321; REF C-6; ADR-035 supersedes ADR-027 D9's one-top-manager rule).
///
/// <para><b>Plain language.</b> An organisation may have more than one top manager (a manager who has no
/// approver of their own). Removing somebody's approver must still work, and the person's month can then be
/// approved by HR.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ApproverRemovalTests : IClassFixture<ReportingLineAuditFixture>
{
    private readonly ReportingLineAuditFixture _fx;

    public ApproverRemovalTests(ReportingLineAuditFixture fx) => _fx = fx;

    /// <summary>
    /// <b>RED.</b> Two top managers; a third person's approver is removed: 204, only that line is closed, and HR
    /// then approves the person's sent month.
    /// <para><b>Red conditions.</b> Today the route counts every top manager in the organisation and refuses
    /// above one: the status assertion fails with "Expected 204, got 409: {"error":"Removing this reporting line
    /// would create multiple roots in the tree"}".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task RemoveThirdPersonsApprover_WithTwoTopManagers_204_AndHrApprovesTheMonth()
    {
        const string org = "S155RL1";
        const string top1 = "s155rl_top1", top2 = "s155rl_top2";
        const string under1 = "s155rl_under1", under2 = "s155rl_under2", person = "s155rl_person";
        const string hr = "s155rl_hr";
        foreach (var id in new[] { top1, top2, under1, under2, person })
            await RegressionSeed.SeedEmployeeAsync(_fx.ConnectionString, id, org, "HK");
        await _fx.SeedLineAsync(under1, top1, orgId: org);
        await _fx.SeedLineAsync(under2, top2, orgId: org);
        await _fx.SeedLineAsync(person, top1, orgId: org);

        // Precondition: the organisation really has two top managers.
        Assert.Equal(2L, await ScalarAsync<long>(
            """
            SELECT COUNT(DISTINCT manager_id) FROM reporting_lines
            WHERE organisation_id = 'S155RL1' AND effective_to IS NULL AND relationship = 'PRIMARY'
              AND manager_id NOT IN (SELECT employee_id FROM reporting_lines
                                     WHERE organisation_id = 'S155RL1' AND effective_to IS NULL
                                       AND relationship = 'PRIMARY')
            """));

        var hrClient = _fx.Viewer(hr, (StatsTidRoles.LocalHR, org));
        var removed = await ReportingLineAuditFixture.SendAsync(
            hrClient, HttpMethod.Delete, $"/api/admin/reporting-lines/{person}",
            precondition: ReportingLineAuditFixture.IfMatch(1));
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.NoContent, removed);

        Assert.Equal("0|1|1", await ScalarAsync<string>(
            """
            SELECT COUNT(*) FILTER (WHERE employee_id = 's155rl_person' AND effective_to IS NULL)::text || '|' ||
                   COUNT(*) FILTER (WHERE employee_id = 's155rl_under1' AND effective_to IS NULL)::text || '|' ||
                   COUNT(*) FILTER (WHERE employee_id = 's155rl_under2' AND effective_to IS NULL)::text
            FROM reporting_lines WHERE organisation_id = 'S155RL1'
            """));

        // ADR-035: a person without an approver is approved by HR.
        var periodId = Guid.NewGuid();
        await ExecuteAsync(
            """
            INSERT INTO approval_periods (period_id, employee_id, org_id, period_start, period_end, period_type,
                                          status, agreement_code, ok_version, employee_approved_at,
                                          employee_approved_by)
            VALUES (@id, 's155rl_person', 'S155RL1', '2026-03-01', '2026-03-31', 'MONTHLY',
                    'EMPLOYEE_APPROVED', 'HK', 'OK24', NOW(), 's155rl_person')
            """, periodId);

        var approved = await ReportingLineAuditFixture.SendAsync(
            hrClient, HttpMethod.Post, $"/api/approval/{periodId}/approve",
            precondition: ReportingLineAuditFixture.IfMatch(1));
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.OK, approved);
        Assert.Equal("APPROVED|s155rl_hr", await ScalarAsync<string>(
            "SELECT status || '|' || approved_by FROM approval_periods WHERE period_id = @id", periodId));
    }

    /// <summary>
    /// <b>GUARD</b> (C-6, ADR-035). A middle manager (reports to a top manager, approves two people) loses their own
    /// approver: 204, and both people still have the middle manager as their approver.
    /// <para><b>Red conditions.</b> Mutations: the removal also closes the lines that point at the person ("Expected:
    /// "0|2"" fails), or the one-top-manager count is restored ("Expected 204, got 409").</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task RemoveMiddleManagersApprover_204_ReportsStillPointAtThem()
    {
        const string org = "S155RL2";
        const string top = "s155rl2_top", middle = "s155rl2_middle", a = "s155rl2_a", b = "s155rl2_b";
        foreach (var id in new[] { top, middle, a, b })
            await RegressionSeed.SeedEmployeeAsync(_fx.ConnectionString, id, org, "HK");
        await _fx.SeedLineAsync(middle, top, orgId: org);
        await _fx.SeedLineAsync(a, middle, orgId: org);
        await _fx.SeedLineAsync(b, middle, orgId: org);

        var removed = await ReportingLineAuditFixture.SendAsync(
            _fx.Viewer("s155rl2_hr", (StatsTidRoles.LocalHR, org)),
            HttpMethod.Delete, $"/api/admin/reporting-lines/{middle}",
            precondition: ReportingLineAuditFixture.IfMatch(1));
        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.NoContent, removed);

        Assert.Equal("0|2", await ScalarAsync<string>(
            """
            SELECT COUNT(*) FILTER (WHERE employee_id = 's155rl2_middle')::text || '|' ||
                   COUNT(*) FILTER (WHERE employee_id IN ('s155rl2_a', 's155rl2_b')
                                      AND manager_id = 's155rl2_middle')::text
            FROM reporting_lines WHERE organisation_id = 'S155RL2' AND effective_to IS NULL
            """));
    }

    private async Task<T> ScalarAsync<T>(string sql, Guid? id = null)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // hardcoded literals at the call sites; the value is a parameter
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        if (id is { } value)
            cmd.Parameters.AddWithValue("id", value);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql, Guid id)
    {
        await using var conn = new NpgsqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // hardcoded literals at the call sites; the value is a parameter
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("id", id);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }
}
