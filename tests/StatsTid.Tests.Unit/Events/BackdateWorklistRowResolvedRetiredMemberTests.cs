using System.Text.Json;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.Events;

/// <summary>
/// DEP-003 and the <c>CalculationResultRetiredMemberTests</c> / <c>RoleConfigOverrideRetiredMemberTests</c> precedent,
/// S150 TASK-15092-T (R-D91): a <see cref="BackdateWorklistRowResolved"/> event stored before its block list was
/// retired (the list of register ids that blocked a "recalculated" claim) must still read, and written back it names
/// no block list. The event type, its name and its registration stay.
///
/// <para>
/// <b>Plain language.</b> The follow-up list used to record, with each resolution, which reasons had blocked HR's
/// "recalculated" claim. That mechanism is gone, so the event no longer has the member. An event written while the
/// member existed (the JSON below, hard-coded as the serializer wrote it) must still deserialise with every other
/// member equal to its JSON, and a replay that writes the event again must not bring the member back.
/// </para>
///
/// <para>
/// <b>Kind R</b> (the assertions hold while the member exists, because it maps, and after the retirement, because the
/// deserialiser skips an unknown member). Discriminating assertions: every remaining member equals the JSON's value;
/// the re-serialised event's member names are exactly the expected set, with the control member <c>triggerCount</c>
/// among them so a naming difference cannot make the absence vacuous. <b>Red conditions:</b> an option that refuses
/// unmapped members (<c>UnmappedMemberHandling.Disallow</c> in <c>EventSerializer</c>'s options) throws on the stored
/// payload (task-local mutation <c>15092-T/L-3</c>); the member brought back onto the event is written back and trips
/// the exact-set assertion (<c>15092-T/L-4</c>).
/// </para>
/// </summary>
public sealed class BackdateWorklistRowResolvedRetiredMemberTests
{
    /// <summary>An event as it was written before the retirement: camelCase, every member present, the retired list among them.</summary>
    private const string StoredJson = """
        {
          "eventType": "BackdateWorklistRowResolved",
          "worklistId": "11111111-1111-1111-1111-111111111111",
          "employeeId": "EMP-S150-15092T",
          "kind": "EXPORTED_MONTH",
          "year": 2026,
          "month": 8,
          "exportId": "22222222-2222-2222-2222-222222222222",
          "resolution": "HANDLED_MANUALLY",
          "reason": "Paid out by hand",
          "blockedBy": ["QUAL-149"],
          "triggerCount": 3,
          "versionBefore": 4,
          "versionAfter": 5,
          "eventId": "aaaaaaaa-0000-0000-0000-000000000009",
          "occurredAt": "2026-08-20T08:00:00Z",
          "version": 1,
          "actorId": "ADM001",
          "actorRole": "GlobalAdmin"
        }
        """;

    [Fact]
    public void StoredEventWithTheRetiredList_StillDeserialises_AndIsWrittenBackWithoutIt()
    {
        var evt = Assert.IsType<BackdateWorklistRowResolved>(
            EventSerializer.Deserialize("BackdateWorklistRowResolved", StoredJson));

        Assert.Equal(Guid.Parse("11111111-1111-1111-1111-111111111111"), evt.WorklistId);
        Assert.Equal("EMP-S150-15092T", evt.EmployeeId);
        Assert.Equal("EXPORTED_MONTH", evt.Kind);
        Assert.Equal(2026, evt.Year);
        Assert.Equal(8, evt.Month);
        Assert.Equal(Guid.Parse("22222222-2222-2222-2222-222222222222"), evt.ExportId);
        Assert.Null(evt.EntitlementType);
        Assert.Null(evt.EntitlementYear);
        Assert.Equal("HANDLED_MANUALLY", evt.Resolution);
        Assert.Equal("Paid out by hand", evt.Reason);
        Assert.Equal(3, evt.TriggerCount);
        Assert.Equal(4L, evt.VersionBefore);
        Assert.Equal(5L, evt.VersionAfter);
        Assert.Equal(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000009"), evt.EventId);
        Assert.Equal(new DateTime(2026, 8, 20, 8, 0, 0, DateTimeKind.Utc), evt.OccurredAt);
        Assert.Equal(1, evt.Version);
        Assert.Equal("ADM001", evt.ActorId);
        Assert.Equal("GlobalAdmin", evt.ActorRole);

        // The converse: written back, the event holds exactly the remaining members (null members are omitted by the
        // serializer's options, so correlationId and the two entitlement members are not there).
        using var written = JsonDocument.Parse(EventSerializer.Serialize(evt));
        var names = written.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var expected = new[]
        {
            "actorId", "actorRole", "eventId", "eventType", "exportId", "employeeId", "kind", "month", "occurredAt",
            "reason", "resolution", "triggerCount", "version", "versionAfter", "versionBefore", "worklistId", "year",
        }.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, names);
    }
}
