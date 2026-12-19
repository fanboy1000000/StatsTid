using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.Serialization;

/// <summary>
/// S150 / TASK-15040-T (DV-3; DEP-003) — a `PayrollExportGenerated` or a `RetroactiveCorrectionRequested` event stored
/// before the record's new flex members existed still reads, and every new member reads as absent (null).
///
/// <para><b>Plain language.</b> The event log is never edited once written. TASK-15040 adds the cap state, the hours the
/// cap removed, the exit facts, the dated exit list and the membership stretches to the two payroll events; every event
/// already in the log predates them. An old event has to keep its meaning: no cap state is not a cap state of
/// "no cap", and no exit list is not an empty list. The stored texts below are the exact lines
/// <c>G1-events.golden</c> held before this task (every optional member set, so they carry the clipped-absences list and
/// the S146 balances too), copied here as literals, not produced by the serializer, so the facts cannot drift with the code
/// they check.</para>
///
/// <para><b>Kind N</b> (names members TASK-15040 creates; the brief calls the pin kind R, but a fact that does not compile
/// before the members exist cannot be shown red by reverting, so its red is a named mutation, 15040-T/L-2: the exit list
/// given a default empty list). Red conditions: a new member given a non-null default (an empty exit list, a state of
/// NO_CAP_CONFIGURED, zero hours), or made required without a fallback, so an old line reads a non-null value or fails
/// to read. The members it did carry are asserted read as written, so a rename of an old member fails too.</para>
/// </summary>
public sealed class S150FlexRecordMembersStoredReadTests
{
    // PayrollExportGenerated as stored before TASK-15040 (G1-events.golden, line "PayrollExportGenerated", at S150 W2b's tip).
    private const string ExportStoredBeforeTheFlexMembers = """
{"eventType":"PayrollExportGenerated","employeeId":"a|b\\c","year":30,"month":25,"exportId":"00000014-aaaa-4bbb-8ccc-000000000014","contentHash":"plain-text","exportedAt":"2026-03-22T08:30:15+01:00","periodId":"0000001b-aaaa-4bbb-8ccc-00000000001b","openingFlexBalance":8.0,"closingFlexBalance":-0.25,"flexProvenance":"plain-text","manifestId":"00000017-aaaa-4bbb-8ccc-000000000017","clippedAbsences":[{"date":"2026-03-09","absenceType":"a|b\\c","stored":-0.25,"credited":7.40},{"date":"2026-03-14","absenceType":"tab\there","stored":8.0,"credited":0.25}],"eventId":"00000013-aaaa-4bbb-8ccc-000000000013","occurredAt":"2026-03-26T08:30:15.1234567Z","version":29,"actorId":"N\u00E6stved","actorRole":"\u00C6\u00D8\u00C5-\u00E6\u00F8\u00E5","correlationId":"00000011-aaaa-4bbb-8ccc-000000000011"}
""";

    // RetroactiveCorrectionRequested as stored before TASK-15040 (G1-events.golden, line "RetroactiveCorrectionRequested").
    private const string CorrectionStoredBeforeTheFlexMembers = """
{"eventType":"RetroactiveCorrectionRequested","employeeId":"\u00C6\u00D8\u00C5-\u00E6\u00F8\u00E5","originalPeriodStart":"2026-04-02","originalPeriodEnd":"2026-04-01","agreementCode":"plain-text","okVersion":"tab\there","reason":"tab\there","correctedByActorId":"a|b\\c","correctionLineCount":20,"totalDifferenceHours":0.25,"idempotencyToken":"00000018-aaaa-4bbb-8ccc-000000000018","previousOkVersion":"plain-text","position":"\u00C6\u00D8\u00C5-\u00E6\u00F8\u00E5","manifestId":"00000019-aaaa-4bbb-8ccc-000000000019","nextPeriodToRecalculateStart":"2026-03-28","nextPeriodToRecalculateEnd":"2026-03-27","openingFlexBalanceUsed":0.25,"closingFlexBalanceBefore":37.00,"closingFlexBalanceAfter":0.5,"flexProvenance":"tab\there","clippedAbsences":[{"date":"2026-03-10","absenceType":"\u00C6r\u00F8 \u00C5/\u00F8 \u003C\u0026\u0027\u0022\u002B\u003E","stored":0.5,"credited":8.0},{"date":"2026-03-15","absenceType":"a|b\\c","stored":-0.25,"credited":7.40}],"eventId":"00000016-aaaa-4bbb-8ccc-000000000016","occurredAt":"2026-03-29T08:30:15.1234567","version":38,"actorId":"N\u00E6stved","actorRole":"\u00C6\u00D8\u00C5-\u00E6\u00F8\u00E5","correlationId":"00000014-aaaa-4bbb-8ccc-000000000014"}
""";

    [Fact]
    public void A_PayrollExportGenerated_stored_before_the_flex_members_reads_every_new_member_null()
    {
        var e = Assert.IsType<PayrollExportGenerated>(
            EventSerializer.Deserialize("PayrollExportGenerated", ExportStoredBeforeTheFlexMembers));

        Assert.Null(e.CapState);
        Assert.Null(e.CapRemovedHours);
        Assert.Null(e.Exits);
        Assert.Null(e.LastExitKind);
        Assert.Null(e.LastExitDate);
        Assert.Null(e.ExitForfeitedHours);
        Assert.Null(e.ExitDeficitHours);
        Assert.Null(e.MinusCapBreachHours);
        Assert.Null(e.DailyCapExcessHours);
        Assert.Null(e.FlexMembershipStretches);
        // the members it did carry are read as written
        Assert.Equal(8.0m, e.OpeningFlexBalance);
        Assert.Equal(-0.25m, e.ClosingFlexBalance);
        Assert.Equal("plain-text", e.FlexProvenance);
        Assert.Equal(2, e.ClippedAbsences!.Count);
    }

    [Fact]
    public void A_RetroactiveCorrectionRequested_stored_before_the_flex_members_reads_every_new_member_null()
    {
        var e = Assert.IsType<RetroactiveCorrectionRequested>(
            EventSerializer.Deserialize("RetroactiveCorrectionRequested", CorrectionStoredBeforeTheFlexMembers));

        Assert.Null(e.CapState);
        Assert.Null(e.CapRemovedHours);
        Assert.Null(e.Exits);
        Assert.Null(e.LastExitKind);
        Assert.Null(e.LastExitDate);
        Assert.Null(e.ExitForfeitedHours);
        Assert.Null(e.ExitDeficitHours);
        Assert.Null(e.MinusCapBreachHours);
        Assert.Null(e.DailyCapExcessHours);
        Assert.Null(e.FlexMembershipStretches);
        // the members it did carry are read as written
        Assert.Equal(0.25m, e.OpeningFlexBalanceUsed);
        Assert.Equal(37.00m, e.ClosingFlexBalanceBefore);
        Assert.Equal(0.5m, e.ClosingFlexBalanceAfter);
        Assert.Equal(2, e.ClippedAbsences!.Count);
    }
}
