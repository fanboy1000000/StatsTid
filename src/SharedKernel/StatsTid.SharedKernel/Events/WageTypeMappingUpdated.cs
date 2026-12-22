namespace StatsTid.SharedKernel.Events;

public sealed class WageTypeMappingUpdated : DomainEventBase
{
    public override string EventType => "WageTypeMappingUpdated";
    public required string TimeType { get; init; }
    public required string WageType { get; init; }
    public required string OkVersion { get; init; }
    public required string AgreementCode { get; init; }
    public string Position { get; init; } = "";

    /// <summary>The first day the row covers. Null on events recorded before the dates were added.</summary>
    public DateOnly? EffectiveFrom { get; init; }

    /// <summary>The first day the row no longer covers; null for an open-ended row.</summary>
    public DateOnly? EffectiveTo { get; init; }
}
