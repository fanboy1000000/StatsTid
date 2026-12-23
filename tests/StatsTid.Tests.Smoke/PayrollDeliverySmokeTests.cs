using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace StatsTid.Tests.Smoke;

/// <summary>
/// S153 / TASK-15311-T (P-8, the journey) — a month exported through the real route reaches the stand-in payroll,
/// named by its export id. The only test that runs the real sender and the real stand-in together.
///
/// <para><b>Needs the Docker Compose stack</b> (payroll <c>:5400</c>, Postgres <c>:5432</c>, stand-in <c>:5600</c>),
/// so it runs in CI only. It exports <c>emp006</c>'s March 2026, which no other smoke test touches; on a database
/// that already holds the month, an unchanged export is a repeat and answers the same export id.</para>
///
/// <para><b>Red conditions:</b> on today's code the export succeeds and the stand-in holds the month's body, but the
/// body carries no <c>messageId</c>: "Assert.True() Failure: the stand-in's body for emp006 March 2026 has no
/// messageId".</para>
/// </summary>
public sealed class PayrollDeliverySmokeTests
{
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(30) };

    private const string PayrollUrl = "http://localhost:5400";
    private const string MockPayrollUrl = "http://localhost:5600";
    private const string PgConnString =
        "Host=localhost;Port=5432;Database=statstid;Username=statstid;Password=statstid_dev";

    // init.sql-seeded employee: STY04, AC, OK24.
    private const string EmployeeId = "emp006";
    private const string OrgId = "STY04";

    // Tuesday 10 March 2026: one vacation day, so the month has a pay line to send.
    private static readonly DateOnly AbsenceDay = new(2026, 3, 10);

    [Fact]
    [Trait("S153", "RED")]
    public async Task AnExportedMonth_ReachesTheStandIn_WithItsExportIdAsMessageId()
    {
        await using var db = new NpgsqlConnection(PgConnString);
        await db.OpenAsync();
        await PayrollCalcAuditSmokeTests.EnsureEmployeeProvisionedAsync(db, EmployeeId);
        await PayrollCalcAuditSmokeTests.EnsureApprovedPeriodAsync(
            db, EmployeeId, OrgId, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        var absenceId = await PayrollCalcAuditSmokeTests.SeedStoredVacationAsync(db, EmployeeId, AbsenceDay, 7.4m);
        await using var cleanup = new PayrollCalcAuditSmokeTests.SeededAbsenceCleanup(db, absenceId);

        var request = new HttpRequestMessage(HttpMethod.Post, $"{PayrollUrl}/api/payroll/calculate-and-export")
        {
            Content = JsonContent.Create(new
            {
                profile = new
                {
                    employeeId = EmployeeId,
                    agreementCode = "AC",
                    okVersion = "OK24",
                    employmentCategory = "Standard",
                    partTimeFraction = 1.0m,
                    orgId = OrgId,
                },
                absences = Array.Empty<object>(),
                periodStart = "2026-03-01",
                periodEnd = "2026-03-31",
            }),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", PayrollCalcAuditSmokeTests.GenerateGlobalAdminToken());

        var response = await _client.SendAsync(request);
        var responseText = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"calculate-and-export expected 200, got {(int)response.StatusCode}: {responseText}");

        // The sender works on its own schedule: wait up to 30 seconds for the month's body to arrive.
        var held = await WaitForMonthAsync(TimeSpan.FromSeconds(30));

        Assert.True(held.TryGetProperty("messageId", out var messageId),
            "the stand-in's body for emp006 March 2026 has no messageId");
        Assert.Equal("EXPORT", held.GetProperty("kind").GetString());
        var exportId = held.GetProperty("exportId").GetGuid();
        Assert.Equal(exportId, messageId.GetGuid());

        using var answer = JsonDocument.Parse(responseText);
        Assert.Equal(exportId, answer.RootElement.GetProperty("exportId").GetGuid());

        var all = await _client.GetFromJsonAsync<JsonElement>($"{MockPayrollUrl}/api/payroll/received");
        Assert.Single(all.EnumerateArray(),
            e => e.TryGetProperty("messageId", out var id) && id.TryGetGuid(out var value) && value == exportId);
    }

    /// <summary>The first body the stand-in holds with a line of this employee in March 2026.</summary>
    private async Task<JsonElement> WaitForMonthAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var all = await _client.GetFromJsonAsync<JsonElement>($"{MockPayrollUrl}/api/payroll/received");
            foreach (var body in all.EnumerateArray())
            {
                if (body.TryGetProperty("lines", out var lines)
                    && lines.EnumerateArray().Any(l =>
                        l.TryGetProperty("employeeId", out var employee) && employee.GetString() == EmployeeId
                        && l.GetProperty("periodStart").GetString()!.StartsWith("2026-03", StringComparison.Ordinal)))
                {
                    return body;
                }
            }

            Assert.True(DateTime.UtcNow < deadline,
                "the stand-in holds no body with a line of emp006 March 2026 after 30 seconds");
            await Task.Delay(250);
        }
    }
}
