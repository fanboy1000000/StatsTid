using StatsTid.Backend.Api.AuditMappers;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.AuditMappers;

/// <summary>
/// S152 / TASK-15222 (AC-22, contract C5) — the audit details of a created and an updated mapping name the days the row
/// covers. An open-ended row has no <c>effectiveTo</c>; an event stored before the dates existed has neither.
/// <para><b>Red conditions.</b> Mutation, one per mapper: leave <c>effectiveFrom</c> and <c>effectiveTo</c> out of the
/// details: that mapper's dated string differs.</para>
/// </summary>
[Trait("S152", "GATE")]
public sealed class WageTypeMappingDatesAuditMapperTests
{
    private const string Members =
        "\"timeType\":\"SICK_DAY\",\"wageType\":\"SLS_0540\",\"okVersion\":\"OK24\",\"agreementCode\":\"HK\",\"position\":\"\"";

    private static readonly AuditProjectionContext Ctx = new(
        ActorId: "ADMIN001", ActorPrimaryOrgId: "ORG_A", CorrelationId: Guid.Empty, OccurredAt: DateTimeOffset.UnixEpoch);

    public static TheoryData<string?, string?, string> Dates => new()
    {
        { "2025-02-01", "2025-03-15", ",\"effectiveFrom\":\"2025-02-01\",\"effectiveTo\":\"2025-03-15\"" },
        { "2025-02-01", null, ",\"effectiveFrom\":\"2025-02-01\"" },
        { null, null, "" },
    };

    [Theory]
    [MemberData(nameof(Dates))]
    public void Created_DetailsNameTheDays(string? from, string? to, string dates)
    {
        var row = new WageTypeMappingCreatedAuditMapper().Map(new WageTypeMappingCreated
        {
            TimeType = "SICK_DAY", WageType = "SLS_0540", OkVersion = "OK24", AgreementCode = "HK",
            EffectiveFrom = Day(from), EffectiveTo = Day(to),
        }, Ctx);

        Assert.Equal("{" + Members + dates + "}", row.DetailsJson);
    }

    [Theory]
    [MemberData(nameof(Dates))]
    public void Updated_DetailsNameTheDays(string? from, string? to, string dates)
    {
        var row = new WageTypeMappingUpdatedAuditMapper().Map(new WageTypeMappingUpdated
        {
            TimeType = "SICK_DAY", WageType = "SLS_0540", OkVersion = "OK24", AgreementCode = "HK",
            EffectiveFrom = Day(from), EffectiveTo = Day(to),
        }, Ctx);

        Assert.Equal("{" + Members + dates + "}", row.DetailsJson);
    }

    private static DateOnly? Day(string? iso) => iso is null ? null : DateOnly.ParseExact(iso, "yyyy-MM-dd");
}
