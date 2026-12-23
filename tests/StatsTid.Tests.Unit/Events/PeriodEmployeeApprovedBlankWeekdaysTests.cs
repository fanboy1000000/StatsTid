using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Events;
using Xunit;

namespace StatsTid.Tests.Unit.Events;

/// <summary>
/// S154 TASK-15405-T, A-5: <c>PeriodEmployeeApproved.BlankWeekdays</c> (contract K1). Null only on events stored
/// before the field existed; the sprint's sends always write the list, empty when there is none.
/// <para>GATE: names the property the sprint creates, so it does not compile before it.</para>
/// </summary>
public class PeriodEmployeeApprovedBlankWeekdaysTests
{
    private static PeriodEmployeeApproved Event(IReadOnlyList<DateOnly>? blank) => new()
    {
        PeriodId = Guid.NewGuid(),
        EmployeeId = "EMP042",
        OrgId = "STY02",
        PeriodStart = new DateOnly(2026, 3, 1),
        PeriodEnd = new DateOnly(2026, 3, 31),
        BlankWeekdays = blank,
    };

    private static PeriodEmployeeApproved RoundTrip(PeriodEmployeeApproved original) =>
        Assert.IsType<PeriodEmployeeApproved>(
            EventSerializer.Deserialize("PeriodEmployeeApproved", EventSerializer.Serialize(original)));

    /// <summary><b>Gate.</b> Mutation: a required (non-nullable) member makes the old payload fail to read.</summary>
    [Fact]
    [Trait("S154", "GATE")]
    public void OldPayloadWithoutTheField_IsReadWithNull()
    {
        var json = """
            {"periodId":"00000000-0000-0000-0000-000000000001","employeeId":"EMP042","orgId":"STY02",
             "periodStart":"2026-03-01","periodEnd":"2026-03-31"}
            """;

        var read = Assert.IsType<PeriodEmployeeApproved>(EventSerializer.Deserialize("PeriodEmployeeApproved", json));

        Assert.Null(read.BlankWeekdays);
    }

    /// <summary><b>Gate.</b> Mutation: the property left out of serialization reads back null.</summary>
    [Fact]
    [Trait("S154", "GATE")]
    public void RecordedDays_SurviveARoundTrip_AndAnEmptyListStaysAList()
    {
        var days = new[] { new DateOnly(2026, 3, 6), new DateOnly(2026, 3, 13) };

        Assert.Equal(days, RoundTrip(Event(days)).BlankWeekdays);

        var empty = RoundTrip(Event(Array.Empty<DateOnly>())).BlankWeekdays;
        Assert.NotNull(empty);
        Assert.Empty(empty!);
    }
}
