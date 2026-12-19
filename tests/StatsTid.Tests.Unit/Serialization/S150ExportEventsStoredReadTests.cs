using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.Serialization;

/// <summary>
/// S150 / TASK-15002-T (QUAL-284, NR-1; DEP-003) — a <c>PayrollExportGenerated</c> or a
/// <c>RetroactiveCorrectionRequested</c> event stored before the sprint, which carries no <c>clippedAbsences</c>,
/// must still be read, and must read as "nothing was clipped".
///
/// <para>
/// <b>Plain language.</b> The event log is never edited once written. S150 adds the list of absences that were
/// counted for less than their stored hours to the two payroll events; every event already in the log predates it.
/// An old event has to keep its meaning: no list, and the absence of a list is not an empty list or a default row.
/// The stored texts below are literals written by hand in the shape the events had before S150; they are not
/// produced by the serializer, so the facts cannot drift with the code they check.
/// </para>
///
/// <para>
/// <b>Kind: N</b> (names <c>ClippedAbsences</c>, a member S150 creates). Red conditions: the old literal reads a
/// non-null <c>ClippedAbsences</c> (the member given a default list, or made required without a fallback).
/// The plan's M-list has no mutation for it; the proof is the extra one named in the TASK-15002-T report (the member
/// defaulted to an empty list).
/// </para>
/// </summary>
public sealed class S150ExportEventsStoredReadTests
{
    // PayrollExportGenerated as stored before S150: no clippedAbsences.
    private const string ExportStoredBeforeS150 =
        "{\"eventType\":\"PayrollExportGenerated\",\"employeeId\":\"EMP001\",\"year\":2026,\"month\":6," +
        "\"exportId\":\"00000014-aaaa-4bbb-8ccc-000000000014\",\"contentHash\":\"abc123\"," +
        "\"exportedAt\":\"2026-07-01T08:30:15+02:00\",\"periodId\":\"0000001b-aaaa-4bbb-8ccc-00000000001b\"," +
        "\"openingFlexBalance\":10.0,\"closingFlexBalance\":12.5,\"flexProvenance\":\"CHAINED\"," +
        "\"manifestId\":\"00000017-aaaa-4bbb-8ccc-000000000017\"," +
        "\"eventId\":\"00000013-aaaa-4bbb-8ccc-000000000013\",\"occurredAt\":\"2026-07-01T06:30:15.1234567Z\"," +
        "\"version\":1}";

    // RetroactiveCorrectionRequested as stored before S150: no clippedAbsences.
    private const string CorrectionStoredBeforeS150 =
        "{\"eventType\":\"RetroactiveCorrectionRequested\",\"employeeId\":\"EMP001\"," +
        "\"originalPeriodStart\":\"2026-06-01\",\"originalPeriodEnd\":\"2026-06-30\"," +
        "\"agreementCode\":\"HK\",\"okVersion\":\"OK26\",\"reason\":\"correction\",\"correctedByActorId\":\"ADMIN1\"," +
        "\"correctionLineCount\":2,\"totalDifferenceHours\":3.5," +
        "\"idempotencyToken\":\"00000018-aaaa-4bbb-8ccc-000000000018\"," +
        "\"manifestId\":\"00000019-aaaa-4bbb-8ccc-000000000019\"," +
        "\"openingFlexBalanceUsed\":10.0,\"closingFlexBalanceBefore\":12.5,\"closingFlexBalanceAfter\":13.0," +
        "\"flexProvenance\":\"CHAINED\"," +
        "\"eventId\":\"00000012-aaaa-4bbb-8ccc-000000000012\",\"occurredAt\":\"2026-07-02T06:30:15.1234567Z\"," +
        "\"version\":1}";

    [Fact]
    public void A_PayrollExportGenerated_stored_without_clippedAbsences_reads_a_null_list()
    {
        var e = Assert.IsType<PayrollExportGenerated>(
            EventSerializer.Deserialize("PayrollExportGenerated", ExportStoredBeforeS150));

        Assert.Null(e.ClippedAbsences);
        // the members it did carry are read as written
        Assert.Equal("EMP001", e.EmployeeId);
        Assert.Equal(12.5m, e.ClosingFlexBalance);
        Assert.Equal("CHAINED", e.FlexProvenance);
    }

    [Fact]
    public void A_RetroactiveCorrectionRequested_stored_without_clippedAbsences_reads_a_null_list()
    {
        var e = Assert.IsType<RetroactiveCorrectionRequested>(
            EventSerializer.Deserialize("RetroactiveCorrectionRequested", CorrectionStoredBeforeS150));

        Assert.Null(e.ClippedAbsences);
        // the members it did carry are read as written
        Assert.Equal("EMP001", e.EmployeeId);
        Assert.Equal(3.5m, e.TotalDifferenceHours);
        Assert.Equal(13.0m, e.ClosingFlexBalanceAfter);
    }
}
