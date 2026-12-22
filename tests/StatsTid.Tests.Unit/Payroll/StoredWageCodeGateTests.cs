using System.Text.Json.Nodes;
using StatsTid.Integrations.Payroll.Services;
using static StatsTid.Tests.Unit.Payroll.StoredWageCodeWorld;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S152 / TASK-15221-T (AC-36; contract C4) - a damaged or incomplete pay-code list, without a database. <b>GATE</b>: these need
/// the <c>wageTypeCodes</c> member TASK-15221 creates; each is proved by the named mutation at the gate. (A member left out of the
/// JSON is pinned on the real event path in <c>Regression/Payroll/StoredWageCodeGateTests</c>.)
/// </summary>
public sealed class StoredWageCodeGateTests
{
    public static IEnumerable<object[]> Damaged() =>
    [
        ["duplicate, same code", new[] { "NORMAL_HOURS|SLS_0110", "NORMAL_HOURS|SLS_0110" }],
        ["duplicate, other code", new[] { "NORMAL_HOURS|SLS_0110", "NORMAL_HOURS|SLS_9999" }],
        ["timeType empty", new[] { "|SLS_0110" }],
        ["wageType empty", new[] { "NORMAL_HOURS|" }],
        ["timeType null", new[] { "<null>|SLS_0110" }],
        ["wageType null", new[] { "NORMAL_HOURS|<null>" }],
    ];

    /// <summary>
    /// <b>GATE.</b> A damaged list is refused <c>replay-manifest-without-frozen-inputs</c> before the rule list and any engine
    /// request.
    /// <para><b>Red conditions (mutations).</b> "Take the first entry" (duplicates), "accept an empty code or time type", "drop the
    /// null check": the replay succeeds or fails differently.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GATE")]
    [MemberData(nameof(Damaged))]
    public async Task DamagedPayCodeList_IsRefused_BeforeTheEngine(string name, string[] entries)
    {
        var run = await ReplayAsync(
            proof => proof["wageTypeCodes"] = new JsonArray(entries.Select(e =>
            {
                var parts = e.Split('|');
                return (JsonNode)Entry(Text(parts[0]), Text(parts[1]));
            }).ToArray()),
            lines: true);

        var refused = Assert.IsType<ReplayRefusedException>(run.Thrown);
        Assert.True(refused.Reason == "replay-manifest-without-frozen-inputs", $"{name}: {refused.Reason}");
        Assert.Equal(0, run.ClassificationCalls);
        Assert.Equal(0, run.EngineRequests);

        static string? Text(string value) => value == "<null>" ? null : value;
    }

    /// <summary>
    /// <b>GATE (one code missing).</b> The list holds no code for the line's time type: refused
    /// <c>replay-wage-type-code-missing</c>.
    /// <para><b>Red conditions (mutation).</b> "Skip the line instead": the replay succeeds with no export line.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task LineWithoutAStoredCode_IsRefusedByItsOwnName()
    {
        var run = await ReplayAsync(proof => proof["wageTypeCodes"] = new JsonArray(Entry("OVERTIME_50", "SLS_0210")), lines: true);

        var refused = Assert.IsType<ReplayRefusedException>(run.Thrown);
        Assert.Equal("replay-wage-type-code-missing", refused.Reason);
    }

    /// <summary>
    /// <b>GATE (the marker differs too).</b> A missing code and another marker: <c>replay-evaluation-model-changed</c>.
    /// <para><b>Red conditions (mutation).</b> "Refuse missing codes before the marker is compared".</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task MissingCodeAndOtherMarker_IsRefusedForTheMarker()
    {
        var run = await ReplayAsync(proof => proof["wageTypeCodes"] = new JsonArray(), lines: true, marker: "monthly-norm-v2");

        var refused = Assert.IsType<ReplayRefusedException>(run.Thrown);
        Assert.Equal("replay-evaluation-model-changed", refused.Reason);
    }

    /// <summary>
    /// <b>GATE (an entry no line needs).</b> It is ignored.
    /// <para><b>Red conditions (mutation).</b> "Refuse unknown entries": the replay is refused.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task SpareEntry_IsIgnored()
    {
        var run = await ReplayAsync(
            proof => proof["wageTypeCodes"] = new JsonArray(Entry("NORMAL_HOURS", "SLS_0110"), Entry("OVERTIME_50", "SLS_0210")),
            lines: true);

        Assert.Null(run.Thrown);
        Assert.Equal("SLS_0110", Assert.Single(run.Result!.ExportLines).WageType);
    }
}
