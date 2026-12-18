using StatsTid.Backend.Api.Contracts;

namespace StatsTid.Tests.Unit.Worklist;

/// <summary>
/// S150 TASK-15092-T (AC-3.7 clause 1 and 2, R-D91, W3c-6) - the follow-up list's three API records hold exactly
/// their members, as written lists. <b>In plain language:</b> the list used to tell HR that a month could not be
/// recalculated, and which reasons blocked it, on the trigger, on the row and on the answer to "resolve". That
/// mechanism is gone, so no record carries any such member. Set equality, not a search for a removed name, so a
/// member added back under any name fails.
///
/// <para>
/// <b>F (Unit).</b> The lists come from the contract as the ledger and TASK-15092's report state it (the three
/// records without the block members), not from reading the code. <b>Red conditions:</b> on TASK-15092's parent
/// (<c>08d4f3d7</c>) the trigger record has 13 members, the row 20 and the resolve answer 6, because the four block
/// members are there, so each set comparison fails; a member added to a record later fails its comparison too
/// (task-local mutation <c>15092-T/L-2</c>: the stamp member put back on the resolve answer).
/// </para>
/// </summary>
public sealed class BackdateWorklistResponseShapeTests
{
    private static string[] PublicMembers(Type type) =>
        type.GetProperties().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    private static string[] Sorted(params string[] names) => names.OrderBy(n => n, StringComparer.Ordinal).ToArray();

    [Fact]
    public void TriggerDto_HoldsExactlyTheTwelveMembers()
    {
        Assert.Equal(
            Sorted("Kind", "EventId", "EffectiveFrom", "AppendedAt", "ActorId", "BaselineContentHash",
                "BaselineSettlementSequence", "BaselineSettlementState", "RecalculatedSince", "ReversedSince",
                "StoredUse", "WouldBeUse"),
            PublicMembers(typeof(BackdateWorklistTriggerDto)));
    }

    [Fact]
    public void Row_HoldsExactlyTheEighteenMembers()
    {
        Assert.Equal(
            Sorted("WorklistId", "EmployeeId", "Kind", "Year", "Month", "ExportId", "EntitlementType", "EntitlementYear",
                "Triggers", "RecalculatedSince", "ReversedSince", "CreatedAt", "CreatedBy", "ResolvedAt", "ResolvedBy",
                "Resolution", "ResolutionReason", "Version"),
            PublicMembers(typeof(BackdateWorklistRow)));
    }

    [Fact]
    public void ResolveResponse_HoldsExactlyTheFiveMembers()
    {
        Assert.Equal(
            Sorted("WorklistId", "EmployeeId", "Resolution", "ResolvedAt", "Version"),
            PublicMembers(typeof(BackdateWorklistResolveResponse)));
    }
}
