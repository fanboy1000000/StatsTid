using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.TestSupport;
using Xunit;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S154 TASK-15405-T: the world the blank-day send classes share (contract K1). A month is filled with hours as
/// time entries that name no project: such a day is not blank and never enters the allocation check, so the blank
/// days under test are the only thing a send can refuse. Docker-gated.
/// </summary>
public abstract class SendBlankDaysTestBase : SendCheckCalendarTestBase
{
    protected SendBlankDaysTestBase(SendCommandMatrixFixture fx) : base(fx) { }

    protected static DateOnly Mar(int day) => new(2026, 3, day);

    protected static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd");

    /// <summary>The four Fridays of March 2026 (REF's example).</summary>
    protected static readonly DateOnly[] MarchFridays = [Mar(6), Mar(13), Mar(20), Mar(27)];

    /// <summary>Registers <paramref name="hoursFor"/> hours on every weekday of the month, except <paramref name="gaps"/>.</summary>
    protected async Task EnterHoursAsync(
        string emp, int year, int month, Func<DateOnly, decimal> hoursFor, params DateOnly[] gaps)
    {
        for (var d = new DateOnly(year, month, 1); d.Month == month; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || gaps.Contains(d) || DanishCalendar.IsHoliday(d))
                continue;
            await AllocatedAsync(emp, d, hoursFor(d), "NORMAL", taskId: null);
        }
    }

    protected static Task<HttpResponseMessage> PostSendWithAckAsync(
        HttpClient client, string emp, int year, int month, params DateOnly[] ack) =>
        client.PostAsJsonAsync("/api/approval/send",
            new { employeeId = emp, year, month, acknowledgedBlankDays = ack.Select(Iso).ToArray() });

    protected static Task<HttpResponseMessage> PostEmployeeApproveWithAckAsync(
        HttpClient client, Guid periodId, params DateOnly[] ack) =>
        client.PostAsJsonAsync($"/api/approval/{periodId}/employee-approve",
            new { acknowledgedBlankDays = ack.Select(Iso).ToArray() });

    /// <summary>The blank-day refusal: 422 with <c>kind:"coverage"</c>. Returns its root.</summary>
    protected static async Task<JsonElement> ReadRefusalAsync(HttpResponseMessage rsp)
    {
        await AssertCoverage422Async(rsp);
        return JsonDocument.Parse(await rsp.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    protected static (DateOnly Date, bool CanAccept, string? Reason) Ok(DateOnly d) => (d, true, null);

    protected static (DateOnly Date, bool CanAccept, string? Reason) No(DateOnly d, string reason) => (d, false, reason);

    /// <summary><c>blankDays</c> exactly, in date order, and <c>missingDays</c> the same dates (K1).</summary>
    protected static void AssertBlankDays(JsonElement root, params (DateOnly Date, bool CanAccept, string? Reason)[] expected)
    {
        Assert.True(root.TryGetProperty("blankDays", out var blank), $"the refusal carries no blankDays: {root}");
        var actual = blank.EnumerateArray().Select(e => (
            e.GetProperty("date").GetString(),
            e.GetProperty("canAccept").GetBoolean(),
            e.GetProperty("reason").ValueKind == JsonValueKind.Null ? null : e.GetProperty("reason").GetString())).ToArray();
        Assert.Equal(expected.Select(x => ((string?)Iso(x.Date), x.CanAccept, x.Reason)).ToArray(), actual);
        Assert.Equal(expected.Select(x => (string?)Iso(x.Date)).ToArray(),
            root.GetProperty("missingDays").EnumerateArray().Select(e => e.GetString()).ToArray());
    }

    /// <summary><c>hoursUnderNorm</c> exactly; <c>null</c> expects a JSON null.</summary>
    protected static void AssertHoursUnderNorm(JsonElement root, decimal? expected)
    {
        Assert.True(root.TryGetProperty("hoursUnderNorm", out var hours), $"the refusal carries no hoursUnderNorm: {root}");
        if (expected is null)
            Assert.Equal(JsonValueKind.Null, hours.ValueKind);
        else
            Assert.Equal(expected.Value, hours.GetDecimal());
    }

    /// <summary>No period row, event, audit line or audit-page row for this employee's send of the month.</summary>
    protected async Task AssertNothingStoredAsync(string emp, int year, int month)
    {
        var start = new DateOnly(year, month, 1);
        Assert.False(await RowExistsAsync(emp, start, start.AddMonths(1).AddDays(-1)));
        Assert.Equal(0L, await CountOutboxTotalAsync($"approval-{emp}-{Iso(start)}"));
        Assert.Equal(0L, await ScalarLongAsync("SELECT COUNT(*) FROM approval_audit WHERE actor_id = @a", ("a", emp)));
        Assert.Equal(0L, await CountAuditProjectionByEmployeeAsync(emp));
    }

    /// <summary>An employee client on a derived host (fixed clock), as <see cref="SendCommandMatrixTestBase.EmployeeClient"/>.</summary>
    protected static HttpClient EmployeeClientOn(WebApplicationFactory<Program> host, string emp, string org)
    {
        var client = host.CreateClient();
        var token = new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid", Audience = "statstid", SigningKey = DevFallbackSigningKey, ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: emp, name: emp, role: StatsTidRoles.Employee, agreementCode: "HK", orgId: org,
            scopes: new[] { new RoleScope(StatsTidRoles.Employee, org, "ORG_ONLY") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected static StringContent EmptyJsonObject() => new("{}", Encoding.UTF8, "application/json");
}
