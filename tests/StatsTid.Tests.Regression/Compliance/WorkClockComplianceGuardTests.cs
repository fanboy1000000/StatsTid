using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression.Compliance;

/// <summary>
/// S152 / TASK-15210-T, AC-7: the compliance read, with a good and an unreadable period stored on one day, in a
/// draft, a sent and an approved month, answers 200 and judges the good one. Real rule engine
/// (<see cref="RestComplianceRealEngineHarness"/>).
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GUARD")]
public sealed class WorkClockComplianceGuardTests : WorkClockComplianceTestBase
{
    /// <summary>
    /// <b>Red conditions</b> (mutation): let the shared parser throw on a value it cannot read; the status 200
    /// assertion fails.
    /// </summary>
    [Theory]
    [InlineData("DRAFT")]
    [InlineData("EMPLOYEE_APPROVED")]
    [InlineData("APPROVED")]
    public Task Compliance_Answers200_AndJudgesTheGoodPeriod(string status) =>
        AssertGoodPeriodJudgedAsync(status, """{"start":"ab:cd","end":"21:00"}""");
}

/// <summary>
/// S152 / TASK-15210, AC-7 (w0.md ruling 19): the same read when the bad element is not a period at all: no start, a
/// null start, a null element.
///
/// <para><b>Red conditions</b>: read the stored JSON as typed <c>WorkInterval</c> objects; the missing start throws
/// while reading, the null element in the reader's own code. A null start did not throw; that row is a guard.</para>
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "RED")]
public sealed class WorkClockComplianceStoredShapeTests : WorkClockComplianceTestBase
{
    [Theory]
    [InlineData("""{"end":"21:00"}""")]
    [InlineData("""{"start":null,"end":"21:00"}""")]
    [InlineData("null")]
    public Task Compliance_WithAnElementOfTheWrongShape_JudgesTheGoodPeriod(string bad) =>
        AssertGoodPeriodJudgedAsync("EMPLOYEE_APPROVED", bad);
}

/// <summary>
/// One Backend with the real rule engine per fact, and the assertion both classes make. The good period is 06:00-20:00
/// on Tuesday 9 June 2026 with nothing on Monday: in the 24 hours before its end the longest rest is 20:00-06:00,
/// 10 h, below the 11 h minimum, so one daily-rest finding proves the period was counted.
/// </summary>
public abstract class WorkClockComplianceTestBase : IAsyncLifetime
{
    private RestComplianceRealEngineHarness _h = null!;

    public async Task InitializeAsync() => _h = await RestComplianceRealEngineHarness.StartAsync();

    public async Task DisposeAsync()
    {
        if (_h is not null)
            await _h.DisposeAsync();
    }

    protected async Task AssertGoodPeriodJudgedAsync(string status, string bad)
    {
        var emp = await _h.SeedEmployeeAsync();
        await _h.InsertWorkTimeAsync(emp, new DateOnly(2026, 6, 9), $$"""[{"start":"06:00","end":"20:00"},{{bad}}]""");
        await _h.InsertPeriodAsync(emp, status, 2026, 6);

        var rsp = await _h.Client(emp).GetAsync($"/api/compliance/{emp}/period?year=2026&month=6");

        Assert.Equal(HttpStatusCode.OK, rsp.StatusCode);
        var body = await rsp.Content.ReadFromJsonAsync<JsonElement>();
        var rest = Assert.Single(new[] { "violations", "warnings" }
            .SelectMany(list => body.GetProperty(list).EnumerateArray())
            .Where(f => f.GetProperty("violationType").GetInt32() == (int)ComplianceViolationType.DAILY_REST)
            .ToList());
        Assert.Equal("2026-06-09", rest.GetProperty("date").GetString());
        Assert.Equal(10.0m, rest.GetProperty("actualValue").GetDecimal());
    }
}
