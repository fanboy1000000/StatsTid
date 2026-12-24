using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.Events;

/// <summary>
/// S156 / TASK-15611-T, contract K3: <c>AbsenceTypeVisibilityChanged { orgId, absenceType, isHidden }</c> survives the
/// store's write and replay read. <b>GATE</b>: needs the type the sprint creates, so it does not compile before 15611.
/// <b>Red conditions</b> (by mutation): leaving the type out of the serializer's map makes <c>Deserialize</c> throw;
/// dropping a member from the type's written form loses its value here.
/// </summary>
public sealed class AbsenceTypeVisibilityChangedTests
{
    [Theory]
    [Trait("S156", "GATE")]
    [InlineData(true)]
    [InlineData(false)]
    public void RoundTrip_PreservesOrgTypeAndHiddenFlag(bool isHidden)
    {
        var original = new AbsenceTypeVisibilityChanged { OrgId = "ORG-001", AbsenceType = "CARE_DAY", IsHidden = isHidden };

        var json = EventSerializer.Serialize(original);
        var replayed = Assert.IsType<AbsenceTypeVisibilityChanged>(
            EventSerializer.Deserialize("AbsenceTypeVisibilityChanged", json));

        Assert.Equal("AbsenceTypeVisibilityChanged", replayed.EventType);
        Assert.Equal("ORG-001", replayed.OrgId);
        Assert.Equal("CARE_DAY", replayed.AbsenceType);
        Assert.Equal(isHidden, replayed.IsHidden);
    }
}
