using System.Text.Json;
using System.Text.Json.Nodes;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Segmentation;
using StatsTid.Tests.Unit.Payroll;

namespace StatsTid.Tests.Unit.Segmentation;

/// <summary>
/// S152 TASK-15221 (QUAL-259; ADR-016 D10) - how a month's stored pay codes are written and read, without a database.
///
/// <para><b>In plain language.</b> A month's proof lists the pay code of each kind of hours. A proof stored before that list
/// existed must still open, with the list "not set", and an entry that has lost a part must open too, so that the replay can name
/// the damage instead of saying the month does not exist. Both are checked on the two stored forms: the event and the table row.
/// </para>
/// </summary>
public sealed class StoredWageCodeShapeTests
{
    private static readonly FrozenWageTypeCode Code = new(new DateOnly(2026, 6, 1), "NORMAL_HOURS", "SLS_0110");

    private static PlanInputs Inputs(IReadOnlyList<FrozenWageTypeCode>? codes) =>
        new([], null, 0m, [], [], 0, "ab12", "cd34", "monthly-norm-v1") { WageTypeCodes = codes };

    /// <summary>The proof as the event stores it (<see cref="EventSerializer"/>), and read back from there after <paramref name="edit"/>.</summary>
    private static (JsonObject Written, PlanInputs Read) ViaEvent(PlanInputs inputs, Action<JsonObject> edit)
    {
        var evt = JsonNode.Parse(EventSerializer.Serialize(new SegmentManifestCreated
        {
            ManifestId = Guid.Parse("00000000-0000-0000-0000-0000000000aa"),
            EmployeeId = "EMP-S152",
            PeriodStart = new DateOnly(2026, 6, 1),
            PeriodEnd = new DateOnly(2026, 6, 30),
            CreatedAt = DateTimeOffset.UnixEpoch,
            CalculationKind = "forward-calc",
            PlanInputs = inputs,
        }))!.AsObject();
        var written = evt["planInputs"]!.AsObject();
        edit(written);
        return (written, ((SegmentManifestCreated)EventSerializer.Deserialize("SegmentManifestCreated", evt.ToJsonString())).PlanInputs!);
    }

    /// <summary>The same for the table row (payroll's own options).</summary>
    private static (JsonObject Written, PlanInputs Read) ViaRow(PlanInputs inputs, Action<JsonObject> edit)
    {
        var written = JsonNode.Parse(JsonSerializer.Serialize(inputs, PcsJsonOptions.Real))!.AsObject();
        edit(written);
        return (written, written.Deserialize<PlanInputs>(PcsJsonOptions.Real)!);
    }

    /// <summary>
    /// The list is written as documented and reads back; an empty list stays an empty list (a month without lines).
    /// <para><b>Red conditions (mutation).</b> Rename the member or an entry's member.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public void Codes_AreWrittenInTheirDocumentedForm_AndReadBack()
    {
        foreach (var (written, read) in new[] { ViaEvent(Inputs([Code]), _ => { }), ViaRow(Inputs([Code]), _ => { }) })
        {
            Assert.Equal(
                """[{"segmentStart":"2026-06-01","timeType":"NORMAL_HOURS","wageType":"SLS_0110"}]""",
                written["wageTypeCodes"]!.ToJsonString());
            Assert.Equal(Code, Assert.Single(read.WageTypeCodes!));
        }
        foreach (var (written, read) in new[] { ViaEvent(Inputs([]), _ => { }), ViaRow(Inputs([]), _ => { }) })
        {
            Assert.Equal("[]", written["wageTypeCodes"]!.ToJsonString());
            Assert.Empty(read.WageTypeCodes!);
        }
    }

    /// <summary>
    /// "Not set" writes no key, and a proof without the key reads as "not set".
    /// <para><b>Red conditions (mutations).</b> Drop <c>[JsonIgnore]</c> from <c>PlanInputs.WageTypeCodes</c>: the row writes
    /// <c>null</c>. Mark it <c>[JsonRequired]</c>: the read throws.</para>
    /// </summary>
    [Fact]
    [Trait("S152", "GATE")]
    public void CodesNotSet_LeaveNoKey_AndReadAsNotSet()
    {
        foreach (var (written, read) in new[] { ViaEvent(Inputs(null), _ => { }), ViaRow(Inputs(null), _ => { }) })
        {
            Assert.False(written.ContainsKey("wageTypeCodes"));
            Assert.Null(read.WageTypeCodes);
        }
    }

    /// <summary>
    /// An entry that has lost a member still opens, with that member null, so the replay's own check refuses it by name.
    /// <para><b>Red conditions (mutation).</b> Mark a member of <c>FrozenWageTypeCode</c> <c>[JsonRequired]</c>: the read
    /// throws.</para>
    /// </summary>
    [Theory]
    [Trait("S152", "GATE")]
    [InlineData("segmentStart")]
    [InlineData("timeType")]
    [InlineData("wageType")]
    public void EntryWithoutAMember_StillOpens(string member)
    {
        void Remove(JsonObject written) => Assert.True(written["wageTypeCodes"]![0]!.AsObject().Remove(member));
        var expected = new FrozenWageTypeCode(
            member == "segmentStart" ? null : Code.SegmentStart,
            member == "timeType" ? null : Code.TimeType,
            member == "wageType" ? null : Code.WageType);

        Assert.Equal(expected, Assert.Single(ViaEvent(Inputs([Code]), Remove).Read.WageTypeCodes!));
        Assert.Equal(expected, Assert.Single(ViaRow(Inputs([Code]), Remove).Read.WageTypeCodes!));
    }
}
