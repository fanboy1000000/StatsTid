using System.Text.Json.Nodes;
using StatsTid.Integrations.Payroll.Services;
using static StatsTid.Tests.Unit.Payroll.StoredWageCodeWorld;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S152 / TASK-15221-T (AC-35, AC-37; contract C4) - a replay reads pay codes from the month's proof and nowhere else.
///
/// <para><b>In plain language.</b> The service here has no pay-code lookup at all, so anything the replay needs about pay codes
/// must come from the stored proof. Without the codes it refuses at once, without asking the Rule Engine anything.</para>
/// </summary>
public sealed class StoredWageCodeReplayTests
{
    /// <summary>
    /// <b>RED (AC-35).</b> A stored proof without <c>wageTypeCodes</c> is refused
    /// <c>replay-manifest-without-frozen-inputs</c> with no rule list request and no engine request.
    /// <para><b>Red conditions.</b> Today the replay accepts it (no exception): <c>Assert.IsType() Failure: Value is null</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task ProofWithoutPayCodes_IsRefused_BeforeTheEngine()
    {
        var run = await ReplayAsync(proof => proof.Remove("wageTypeCodes"), lines: false);

        var refused = Assert.IsType<ReplayRefusedException>(run.Thrown);
        Assert.Equal("replay-manifest-without-frozen-inputs", refused.Reason);
        Assert.Equal(0, run.ClassificationCalls);
        Assert.Equal(0, run.EngineRequests);
    }

    /// <summary>
    /// <b>GUARD (AC-35, a month without lines).</b> A month whose engine answers no lines stores an empty list and replays.
    /// <para><b>Red conditions (mutation).</b> "Treat an empty list as missing": the replay is refused.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GUARD")]
    public async Task MonthWithoutLines_Replays()
    {
        var run = await ReplayAsync(_ => { }, lines: false);

        Assert.Null(run.Thrown);
        Assert.True(run.Result!.Success, run.Result.ErrorMessage);
        Assert.Empty(run.Result.ExportLines);
    }

    /// <summary>
    /// <b>RED (AC-37).</b> A replay on a service with no mapping lookup, whose proof holds the code of its one line, succeeds and
    /// exports that code.
    /// <para><b>Red conditions.</b> Today the replay calls the lookup, which this service lacks: a
    /// <c>NullReferenceException</c> from <c>PeriodCalculationService.EvaluateAsync</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "RED")]
    public async Task ReplayWithoutAMappingLookup_ExportsTheStoredCode()
    {
        var run = await ReplayAsync(proof => proof["wageTypeCodes"] = new JsonArray(Entry("NORMAL_HOURS", "SLS_0110")), lines: true);

        Assert.Null(run.Thrown);
        Assert.True(run.Result!.Success, run.Result.ErrorMessage);
        var line = Assert.Single(run.Result.ExportLines);
        Assert.Equal("SLS_0110", line.WageType);
        Assert.Equal(7.4m, line.Hours);
    }
}
