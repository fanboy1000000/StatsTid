using System.Text.Json;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Models;

/// <summary>
/// DEP-003 and TASK-14816's precedent (<c>RoleConfigOverrideRetiredMemberTests</c>), S150 TASK-15070: a
/// <see cref="CalculationResult"/> written before <c>NormPeriodWeeks</c> was retired (ADR-043: the norm is the calendar
/// month's, there is no multi-week norm period) must still read.
///
/// <para>
/// <b>Which payloads these are.</b> No event or table stores a <see cref="CalculationResult"/>: the "stored payloads" are
/// the rule engine's JSON answers, which payroll reads (<c>PeriodCalculationService</c>, through its <c>JsonOptions</c>) and
/// writes into the response bodies it hands the Backend. An answer that still carries <c>"normPeriodWeeks": 4</c> (a
/// rule-engine build from before the retirement, or a captured answer) must deserialise with every remaining member equal to
/// the JSON, and written back it must name no <c>normPeriodWeeks</c>. Both option sets that read or write these answers
/// are used: payroll's <c>PeriodCalculationService.JsonOptions</c> (camelCase, case-insensitive, string enums) and
/// <c>System.Text.Json</c>'s web defaults (<c>JsonSerializerDefaults.Web</c>, what the hosts' minimal-API and
/// <c>ReadFromJsonAsync</c> reads use).
/// </para>
///
/// <para>
/// <b>Kind R</b> (an existing behaviour kept: the assertions hold while the member exists, because it maps, and after its
/// retirement, because the deserialiser skips an unknown member). <b>Red conditions:</b> an option that refuses unmapped
/// members (<c>UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow</c>) throws on the stored payload; the member
/// brought back onto <see cref="CalculationResult"/> is written back and trips the converse assertion (task-local mutation
/// <c>15070-T/L-5</c>).
/// </para>
/// </summary>
public sealed class CalculationResultRetiredMemberTests
{
    /// <summary>An answer as the engine wrote it before the retirement: camelCase, every member present, the retired one among them (hard-coded).</summary>
    private const string StoredAnswer = """
        {
          "ruleId": "NORM_CHECK_37H",
          "employeeId": "EMP-S150-15070T",
          "success": true,
          "lineItems": [
            { "timeType": "NORMAL_HOURS", "hours": 7.40, "rate": 1.0, "date": "2026-10-01" },
            { "timeType": "OVERTIME_50", "hours": 1.50, "rate": 1.5, "date": "2026-10-02" }
          ],
          "errorMessage": null,
          "normHoursTotal": 162.80,
          "normPeriodWeeks": 4,
          "actualHoursTotal": 160.00,
          "deviation": -2.80,
          "normFulfilled": false,
          "manifestId": "11111111-2222-3333-4444-555555555555"
        }
        """;

    public static TheoryData<string> OptionSets => new() { "PeriodCalculationService.JsonOptions", "JsonSerializerDefaults.Web" };

    private static JsonSerializerOptions Options(string name) => name switch
    {
        "PeriodCalculationService.JsonOptions" => PeriodCalculationService.JsonOptions,
        "JsonSerializerDefaults.Web" => new JsonSerializerOptions(JsonSerializerDefaults.Web),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory]
    [MemberData(nameof(OptionSets))]
    public void AnswerWithNormPeriodWeeks_StillDeserialises_EveryRemainingMemberEqualsTheJson(string optionSet)
    {
        var options = Options(optionSet);

        var result = JsonSerializer.Deserialize<CalculationResult>(StoredAnswer, options);

        Assert.NotNull(result);
        Assert.Equal("NORM_CHECK_37H", result!.RuleId);
        Assert.Equal("EMP-S150-15070T", result.EmployeeId);
        Assert.True(result.Success);
        Assert.Null(result.ErrorMessage);
        Assert.Equal(162.80m, result.NormHoursTotal);
        Assert.Equal(160.00m, result.ActualHoursTotal);
        Assert.Equal(-2.80m, result.Deviation);
        Assert.False(result.NormFulfilled);
        Assert.Equal(Guid.Parse("11111111-2222-3333-4444-555555555555"), result.ManifestId);
        Assert.Collection(
            result.LineItems,
            first =>
            {
                Assert.Equal("NORMAL_HOURS", first.TimeType);
                Assert.Equal(7.40m, first.Hours);
                Assert.Equal(1.0m, first.Rate);
                Assert.Equal(new DateOnly(2026, 10, 1), first.Date);
            },
            second =>
            {
                Assert.Equal("OVERTIME_50", second.TimeType);
                Assert.Equal(1.50m, second.Hours);
                Assert.Equal(1.5m, second.Rate);
                Assert.Equal(new DateOnly(2026, 10, 2), second.Date);
            });
    }

    [Theory]
    [MemberData(nameof(OptionSets))]
    public void AnswerReadFromAStoredPayload_IsWrittenBackWithoutNormPeriodWeeks(string optionSet)
    {
        var options = Options(optionSet);
        var result = JsonSerializer.Deserialize<CalculationResult>(StoredAnswer, options)!;

        using var written = JsonDocument.Parse(JsonSerializer.Serialize(result, options));
        var names = written.RootElement.EnumerateObject().Select(p => p.Name).ToList();

        // normHoursTotal is the control: the writer does write the period figures, so a naming difference cannot make this vacuous.
        Assert.Contains(names, n => string.Equals(n, "normHoursTotal", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, n => string.Equals(n, "normPeriodWeeks", StringComparison.OrdinalIgnoreCase));
    }
}
