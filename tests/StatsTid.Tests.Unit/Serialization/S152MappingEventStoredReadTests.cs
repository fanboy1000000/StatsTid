using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.Serialization;

/// <summary>
/// S152 / TASK-15222 (contract C5; DEP-003) — an event stored before the mapping events carried dates still reads, with no
/// dates, and is written back as the same bytes. The stored text is the G1 golden line from before the dates.
/// <para><b>Red conditions.</b> Mutation: mark <c>EffectiveFrom</c> <c>[JsonRequired]</c> on the event: reading the stored text
/// throws a <c>JsonException</c> about the missing member.</para>
/// </summary>
[Trait("S152", "GATE")]
public sealed class S152MappingEventStoredReadTests
{
    private const string Members =
        """
        "timeType":"plain-text","wageType":"a|b\\c","okVersion":"N\u00E6stved","agreementCode":"plain-text","position":"\u00C6\u00D8\u00C5-\u00E6\u00F8\u00E5","eventId":"00000006-aaaa-4bbb-8ccc-000000000006","occurredAt":"2026-03-08T08:30:15.1234567Z","version":12,"actorId":"N\u00E6stved","actorRole":"\u00C6\u00D8\u00C5-\u00E6\u00F8\u00E5","correlationId":"00000005-aaaa-4bbb-8ccc-000000000005"}
        """;

    [Fact]
    public void Created_StoredWithoutDates_ReadsAndWritesBackUnchanged()
    {
        const string stored = "{\"eventType\":\"WageTypeMappingCreated\"," + Members;

        var read = Assert.IsType<WageTypeMappingCreated>(EventSerializer.Deserialize("WageTypeMappingCreated", stored));

        Assert.Equal(("plain-text", "a|b\\c"), (read.TimeType, read.WageType));
        Assert.Null(read.EffectiveFrom);
        Assert.Null(read.EffectiveTo);
        Assert.Equal(stored, EventSerializer.Serialize(read));
    }

    [Fact]
    public void Updated_StoredWithoutDates_ReadsAndWritesBackUnchanged()
    {
        const string stored = "{\"eventType\":\"WageTypeMappingUpdated\"," + Members;

        var read = Assert.IsType<WageTypeMappingUpdated>(EventSerializer.Deserialize("WageTypeMappingUpdated", stored));

        Assert.Equal(("plain-text", "a|b\\c"), (read.TimeType, read.WageType));
        Assert.Null(read.EffectiveFrom);
        Assert.Null(read.EffectiveTo);
        Assert.Equal(stored, EventSerializer.Serialize(read));
    }
}
