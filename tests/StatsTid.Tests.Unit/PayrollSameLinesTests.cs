using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit;

/// <summary>
/// S153 / TASK-15310-T (P-4b) — "same lines": the same lines, each as many times, on every field except the calculation id
/// (<c>ManifestId</c>); amounts by value; an empty text differs from a missing one.
/// <para><b>Red conditions (GATE).</b> <c>PayrollExportManifest.SameLines</c> does not exist before TASK-15310. Mutations:
/// compare as sets (<see cref="OneLineTwiceAgainstOnce_Differs"/>); drop one field from the comparison (that field's case);
/// treat null as empty.</para>
/// </summary>
[Trait("S153", "GATE")]
public sealed class PayrollSameLinesTests
{
    private static PayrollExportLine Line(
        string employeeId = "emp1", string wageType = "SLS_0110", decimal hours = 7.4m, decimal amount = 100m,
        int startDay = 1, int endDay = 30, string okVersion = "OK26", string? rule = "NORM_CHECK_37H",
        string? timeType = "NORMAL_HOURS", Guid manifest = default) => new()
    {
        EmployeeId = employeeId,
        WageType = wageType,
        Hours = hours,
        Amount = amount,
        PeriodStart = new DateOnly(2026, 6, startDay),
        PeriodEnd = new DateOnly(2026, 6, endDay),
        OkVersion = okVersion,
        SourceRuleId = rule,
        SourceTimeType = timeType,
        ManifestId = manifest,
    };

    private static bool Same(PayrollExportLine[] a, PayrollExportLine[] b) => PayrollExportManifest.SameLines(a, b);

    /// <summary>Both directions: neither argument order may answer differently.</summary>
    private static void AssertSame(bool expected, PayrollExportLine[] a, PayrollExportLine[] b)
    {
        Assert.Equal(expected, Same(a, b));
        Assert.Equal(expected, Same(b, a));
    }

    [Fact]
    public void Identical_AndReordered_AreTheSame()
    {
        var a = Line(wageType: "SLS_0110");
        var b = Line(wageType: "SLS_0540", timeType: "SICK_DAY");

        AssertSame(true, [a, b], [b, a]);
        AssertSame(true, [], []);
    }

    [Fact]
    public void DecimalsCompareByValue() =>
        AssertSame(true, [Line(hours: 2.0m, amount: 5.0m)], [Line(hours: 2.00m, amount: 5.000m)]);

    [Fact]
    public void OnlyTheCalculationIdDiffers_IsTheSame() =>
        AssertSame(true, [Line(manifest: Guid.NewGuid())], [Line(manifest: Guid.NewGuid())]);

    [Fact]
    public void OneLineTwiceAgainstOnce_Differs()
    {
        AssertSame(false, [Line(), Line()], [Line()]);
        AssertSame(true, [Line(), Line()], [Line(), Line()]);
        AssertSame(false, [], [Line()]);
    }

    /// <summary>Same count and same distinct lines, different multiplicities.</summary>
    [Fact]
    public void SameCountDifferentMultiplicities_Differs()
    {
        var a = Line(hours: 1m);
        var b = Line(hours: 2m);

        AssertSame(false, [a, a, b], [a, b, b]);
    }

    public static TheoryData<string> Fields => new()
    {
        "employeeId", "wageType", "hours", "amount", "periodStart", "periodEnd", "okVersion", "sourceRuleId",
        "sourceTimeType",
    };

    [Theory]
    [MemberData(nameof(Fields))]
    public void EachOtherFieldAlone_Differs(string field)
    {
        var changed = field switch
        {
            "employeeId" => Line(employeeId: "emp2"),
            "wageType" => Line(wageType: "SLS_0540"),
            "hours" => Line(hours: 7.5m),
            "amount" => Line(amount: 101m),
            "periodStart" => Line(startDay: 2),
            "periodEnd" => Line(endDay: 29),
            "okVersion" => Line(okVersion: "OK24"),
            "sourceRuleId" => Line(rule: "OTHER_RULE"),
            "sourceTimeType" => Line(timeType: "OVERTIME"),
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };

        AssertSame(false, [Line()], [changed]);
    }

    [Theory]
    [InlineData("sourceRuleId")]
    [InlineData("sourceTimeType")]
    public void MissingAndEmptyText_Differ(string field)
    {
        var missing = field == "sourceRuleId" ? Line(rule: null) : Line(timeType: null);
        var empty = field == "sourceRuleId" ? Line(rule: "") : Line(timeType: "");

        AssertSame(false, [missing], [empty]);
        AssertSame(true, [missing], [missing]);
    }
}
