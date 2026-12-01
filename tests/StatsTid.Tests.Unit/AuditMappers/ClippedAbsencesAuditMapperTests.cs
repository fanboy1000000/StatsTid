using StatsTid.Infrastructure.AuditMappers;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.AuditMappers;

/// <summary>
/// S150 TASK-15004-T (R-5a-1; QUAL-284, NR-1) — the two payroll audit mappers name the absences a month counted for
/// less than their stored hours.
///
/// <para><b>Plain language.</b> When a day's room runs out, a vacation row can count for fewer hours than it is stored
/// at; the payroll export and the retroactive correction carry that list on their event. The audit row HR reads must
/// name each cut absence, or the cut is invisible after the fact. The list is written as <c>clippedAbsences</c>, last,
/// one object per row in event order (date, absence code, stored hours, credited hours), and is absent, never an empty
/// array, when the event carries none. The keys that were there before do not move.</para>
///
/// <para>Expected strings are written from the catalog's key names and the event's own order, never from a run. All
/// facts are local (no Docker). Kind F on <c>43228bf7</c>, where neither mapper projects the list (the key is absent,
/// so the two-clip facts fail on their string equality); the null and the unchanged-keys facts are kind R.</para>
///
/// <para>Mutation <c>15004-T/L-1</c>: delete the <c>clippedAbsences = ...</c> line from
/// <c>RetroactiveCorrectionRequestedAuditMapper</c> only. The two retroactive facts that carry clips turn red; the two
/// export-mapper facts stay green (each mapper has its own pair).</para>
/// </summary>
public class ClippedAbsencesAuditMapperTests
{
    private static readonly AuditProjectionContext Ctx = new(
        ActorId: "ADMIN001",
        ActorPrimaryOrgId: "ORG_A",
        CorrelationId: Guid.Empty,
        OccurredAt: DateTimeOffset.UnixEpoch,
        ResolvedTargetOrgId: "ORG_EMP");

    // Two rows in event order: the second is earlier in the calendar than the first, so a mapper that sorts fails.
    private static readonly IReadOnlyList<ClippedAbsence> TwoClips = new[]
    {
        new ClippedAbsence { Date = new DateOnly(2026, 6, 10), AbsenceType = "VACATION", Stored = 7.4m, Credited = 3.7m },
        new ClippedAbsence { Date = new DateOnly(2026, 6, 3), AbsenceType = "SPECIAL_HOLIDAY", Stored = 3.7m, Credited = 0m },
    };

    private const string TwoClipsJson =
        "\"clippedAbsences\":[{\"date\":\"2026-06-10\",\"absenceType\":\"VACATION\",\"stored\":7.4,\"credited\":3.7},{\"date\":\"2026-06-03\",\"absenceType\":\"SPECIAL_HOLIDAY\",\"stored\":3.7,\"credited\":0}]";

    private static PayrollExportGenerated Export(IReadOnlyList<ClippedAbsence>? clips) => new()
    {
        EmployeeId = "EMP042",
        Year = 2026,
        Month = 6,
        ExportId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        ContentHash = "abc123",
        ExportedAt = new DateTimeOffset(2026, 7, 1, 8, 0, 0, TimeSpan.Zero),
        OpeningFlexBalance = 0m,
        ClosingFlexBalance = -3.5m,
        FlexProvenance = "LEDGER_START",
        ClippedAbsences = clips,
    };

    private const string ExportPrefix =
        "{\"action\":\"PAYROLL_EXPORTED\",\"employeeId\":\"EMP042\",\"year\":2026,\"month\":6,\"exportId\":\"11111111-1111-1111-1111-111111111111\",\"contentHash\":\"abc123\",\"exportedAt\":\"2026-07-01T08:00:00+00:00\",\"openingFlexBalance\":0,\"closingFlexBalance\":-3.5,\"flexProvenance\":\"LEDGER_START\"";

    private static RetroactiveCorrectionRequested Correction(IReadOnlyList<ClippedAbsence>? clips) => new()
    {
        EmployeeId = "EMP042",
        OriginalPeriodStart = new DateOnly(2026, 6, 1),
        OriginalPeriodEnd = new DateOnly(2026, 6, 30),
        AgreementCode = "HK",
        OkVersion = "OK26",
        Reason = "r",
        CorrectedByActorId = "ADMIN-1",
        CorrectionLineCount = 2,
        TotalDifferenceHours = 1.5m,
        ManifestId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
        OpeningFlexBalanceUsed = 4.5m,
        ClosingFlexBalanceBefore = 10m,
        ClosingFlexBalanceAfter = 12.75m,
        FlexProvenance = "CHAINED",
        ClippedAbsences = clips,
    };

    private const string CorrectionPrefix =
        "{\"employeeId\":\"EMP042\",\"originalPeriodStart\":\"2026-06-01\",\"originalPeriodEnd\":\"2026-06-30\",\"agreementCode\":\"HK\",\"okVersion\":\"OK26\",\"reason\":\"r\",\"correctedByActorId\":\"ADMIN-1\",\"correctionLineCount\":2,\"totalDifferenceHours\":1.5,\"manifestId\":\"22222222-2222-2222-2222-222222222222\",\"openingFlexBalanceUsed\":4.5,\"closingFlexBalanceBefore\":10,\"closingFlexBalanceAfter\":12.75,\"flexProvenance\":\"CHAINED\"";

    /// <summary>
    /// Kind F. An export event carrying two clip rows gives an audit row whose <c>clippedAbsences</c> names both, in
    /// event order (10 June before 3 June), each with date, code, stored and credited hours, as the LAST key after the
    /// flex keys. Red conditions: a mapper that omits the key (the string lacks it), sorts the rows, or renames a member
    /// fails the equality.
    /// </summary>
    [Fact]
    public void PayrollExportGenerated_TwoClips_AreNamedInEventOrder_AfterTheFlexKeys()
    {
        var row = new PayrollExportGeneratedAuditMapper().Map(Export(TwoClips), Ctx);

        Assert.Equal(ExportPrefix + "," + TwoClipsJson + "}", row.DetailsJson);
    }

    /// <summary>
    /// Kind R (key absent). An export event with a null list, and one with an empty list, gives no <c>clippedAbsences</c>
    /// key: the details are the pre-S150 string, the flex keys still projected. Red conditions: a mapper that writes the
    /// key as <c>null</c> or <c>[]</c> fails the equality.
    /// </summary>
    [Fact]
    public void PayrollExportGenerated_NullOrEmptyClips_ProjectNoKey_ExistingKeysUnchanged()
    {
        var withNull = new PayrollExportGeneratedAuditMapper().Map(Export(null), Ctx);
        var withEmpty = new PayrollExportGeneratedAuditMapper().Map(Export(Array.Empty<ClippedAbsence>()), Ctx);

        Assert.Equal(ExportPrefix + "}", withNull.DetailsJson);
        Assert.Equal(ExportPrefix + "}", withEmpty.DetailsJson);
    }

    /// <summary>
    /// Kind F. As the export fact, for the correction mapper: two clip rows are named in event order after the four flex
    /// keys. Red conditions: mutation <c>15004-T/L-1</c> (the projection removed from this mapper) or a mapper that
    /// never projected it; the string equality fails.
    /// </summary>
    [Fact]
    public void RetroactiveCorrectionRequested_TwoClips_AreNamedInEventOrder_AfterTheFlexKeys()
    {
        var row = new RetroactiveCorrectionRequestedAuditMapper().Map(Correction(TwoClips), Ctx);

        Assert.Equal(CorrectionPrefix + "," + TwoClipsJson + "}", row.DetailsJson);
    }

    /// <summary>
    /// Kind R. A correction event with a null list, and one with an empty list, gives no <c>clippedAbsences</c> key; the
    /// before/after flex mirror (<c>openingFlexBalanceUsed</c>, <c>closingFlexBalanceBefore</c>,
    /// <c>closingFlexBalanceAfter</c>, <c>flexProvenance</c>) still projects. Red conditions: a mapper that writes
    /// <c>null</c> or <c>[]</c> for the key, or loses a flex key while editing, fails the equality.
    /// </summary>
    [Fact]
    public void RetroactiveCorrectionRequested_NullOrEmptyClips_ProjectNoKey_FlexMirrorStillProjects()
    {
        var withNull = new RetroactiveCorrectionRequestedAuditMapper().Map(Correction(null), Ctx);
        var withEmpty = new RetroactiveCorrectionRequestedAuditMapper().Map(Correction(Array.Empty<ClippedAbsence>()), Ctx);

        Assert.Equal(CorrectionPrefix + "}", withNull.DetailsJson);
        Assert.Equal(CorrectionPrefix + "}", withEmpty.DetailsJson);
    }
}
