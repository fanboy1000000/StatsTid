using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.Serialization;

/// <summary>
/// S150 / TASK-15001-T (r3.1 REF:160; ADR-045 D4, DEP-003) — an <c>EntitlementBalanceRevalued</c> event stored
/// before the sprint, which carries no <c>triggerKind</c>, must still be read, and must read as a profile change.
///
/// <para>
/// <b>Plain language.</b> The event log is never edited once written. S150 adds "what caused this revaluation" to
/// the event; every event already in the log predates that, and a profile change was then the only thing that could
/// cause one. So an old event has to keep its meaning: it reads as a profile change, with the two settled-year
/// members (the use that was withheld, and the pending use after the write) empty. The stored text below is a
/// literal written by hand in the shape the event had before S150; it is not produced by the serializer, so the
/// fact cannot drift with the code it checks.
/// </para>
///
/// <para>
/// <b>Kind: N</b> (names <c>TriggerKind</c>, <c>WithheldUsedDelta</c>, <c>PendingUsedDeltaAfter</c>, members S150
/// creates). Red conditions: the old literal reads any <c>TriggerKind</c> other than <c>PROFILE_CHANGE</c> (the
/// default removed, or the member made required or nullable without a fallback), or reads either settled-year member
/// as non-null. The plan's M-list has no mutation for it; the proof is the extra one named in the TASK-15001-T
/// report (the default removed).
/// </para>
/// </summary>
public sealed class S150EntitlementBalanceRevaluedStoredReadTests
{
    // The event as stored before S150: no triggerKind, withheldUsedDelta or pendingUsedDeltaAfter.
    private const string StoredBeforeS150 =
        "{\"eventType\":\"EntitlementBalanceRevalued\",\"employeeId\":\"EMP001\",\"entitlementType\":\"VACATION\"," +
        "\"entitlementYear\":2026,\"replacements\":[{\"absenceEventId\":\"0000000c-aaaa-4bbb-8ccc-00000000000c\"," +
        "\"newFeriedage\":0.5}],\"usedDelta\":0.25,\"triggeringProfileEventId\":\"00000011-aaaa-4bbb-8ccc-000000000011\"," +
        "\"eventId\":\"00000012-aaaa-4bbb-8ccc-000000000012\",\"occurredAt\":\"2026-03-10T08:30:15.1234567Z\"," +
        "\"version\":3}";

    private static EntitlementBalanceRevalued Read(string json) =>
        Assert.IsType<EntitlementBalanceRevalued>(EventSerializer.Deserialize("EntitlementBalanceRevalued", json));

    [Fact]
    public void An_event_stored_without_the_new_members_reads_as_a_profile_change_with_both_settled_year_members_empty()
    {
        var e = Read(StoredBeforeS150);

        Assert.Equal("PROFILE_CHANGE", e.TriggerKind);
        Assert.Null(e.WithheldUsedDelta);
        Assert.Null(e.PendingUsedDeltaAfter);
        // the members it did carry are read as written
        Assert.Equal("EMP001", e.EmployeeId);
        Assert.Equal(0.25m, e.UsedDelta);
        Assert.Equal(Guid.Parse("00000011-aaaa-4bbb-8ccc-000000000011"), e.TriggeringProfileEventId);
    }

    [Fact]
    public void A_stored_trigger_kind_is_read_as_written_not_replaced_by_the_default()
    {
        var withKind = StoredBeforeS150.Replace("\"version\":3}", "\"version\":3,\"triggerKind\":\"SKEMA_SAVE\"," +
            "\"withheldUsedDelta\":-1.5,\"pendingUsedDeltaAfter\":2.0}");

        var e = Read(withKind);

        Assert.Equal("SKEMA_SAVE", e.TriggerKind);
        Assert.Equal(-1.5m, e.WithheldUsedDelta);
        Assert.Equal(2.0m, e.PendingUsedDeltaAfter);
    }

    [Fact]
    public void A_stored_null_trigger_kind_also_reads_as_a_profile_change()
    {
        var e = Read(StoredBeforeS150.Replace("\"version\":3}", "\"version\":3,\"triggerKind\":null}"));

        Assert.Equal("PROFILE_CHANGE", e.TriggerKind);
    }
}
