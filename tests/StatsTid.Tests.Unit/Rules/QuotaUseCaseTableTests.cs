using System.Text.Json;
using StatsTid.Backend.Api.Services;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15003-T (AC-0.2, AC-0.9; R-D4; the Backend lane) — the shared day-allocation case table, read for
/// the quota use of each row.
///
/// <para><b>Plain language.</b> The table (<c>tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json</c>)
/// holds worked days with their answers. The engine lane (<see cref="DayAllocationCaseTableTests"/>) checks the
/// hours each absence gets; this lane checks the <b>days</b> a vacation, særlige feriedage, care or senior row then
/// counts against the year's quota: its allocated hours divided by the day's planned hours (3.3 / 7.0 = 0.4714), 0
/// when the day left it nothing, and 1.0 for a whole-day care or senior day that got any room. The <c>use</c> column
/// was worked out by hand from r3.1 REF:148 and written beside each row; a code that draws on no quota (sick days,
/// unpaid leave) has <c>null</c>.</para>
///
/// <para><b>Seam.</b> <see cref="QuotaUseDeriver.DeriveDay"/>, the pure derivation every re-deriving writer shares,
/// is called with the row's planned hours, its worked hours and its rows. The recorded use of each row is a
/// sentinel (9.9), so a derivation that fell back to "left as recorded" would show.</para>
///
/// <para><b>Kind N</b> (names <see cref="QuotaUseDeriver"/>, which this sprint creates). Proved red by the named
/// mutation M-7 (the use is the stored hours divided by the planned hours instead of the allocated): it turns red
/// the rows where the day clips a quota row, <c>register-day-7.4-on-7.0</c>, <c>sick-then-vacation-on-7.0</c>,
/// <c>vacation-listed-before-sick-on-7.0</c> and <c>entries-3.33-against-intervals-3.3333</c> (and its interval
/// twin). <see cref="NoCoveringProfile_LeavesEveryQuotaRowAsRecorded"/> is kind F (REF:148's third sentence).
/// The rounding facts are kind R for the allocation (the engine lane's M-4 covers it) and N for
/// <see cref="QuotaUseDeriver.WorkTimeDayHours"/>.</para>
///
/// <para>Red conditions: for each row, the derived use (index for index, null for a non-quota code) must equal the
/// table's <c>use</c>; a table with a row lacking <c>use</c> fails the non-vacuity fact.</para>
///
/// <para><b>The custom (S150 TASK-15050-T; P-2's W2d rows; RQ-f).</b> The derivation is handed each row's
/// <c>customHours</c>, the day's paid customary day given to everyone, which takes the day's room before any absence
/// (<see cref="QuotaUseDeriver.DeriveDay"/>'s <c>customHours</c>, which TASK-15050 creates; W2d-1). A closure day's credit
/// is 0, so its row passes 0. Kind <b>N</b> for the custom: <c>vacation-under-whole-day-custom</c> is red under
/// 15050-T/L-4 (the derivation passes no custom: the vacation takes the room and uses 7.4 / 7.4 = 1.0 instead of 0).</para>
/// </summary>
public class QuotaUseCaseTableTests
{
    private static readonly string[] QuotaCodes = ["VACATION", "CARE_DAY", "SENIOR_DAY", "SPECIAL_HOLIDAY_ALLOWANCE"]; // REF:51

    private sealed record TableRow(string Type, decimal Stored, decimal Allocated, decimal? Use);

    private sealed record TableCase(
        string Id, decimal Planned, decimal WorkedEntries, IReadOnlyList<(string Start, string End)> Intervals,
        decimal CustomHours, IReadOnlyList<TableRow> Rows);

    private static IReadOnlyList<TableCase> Cases() =>
        DayAllocationCaseTableTests.ReadTable().GetProperty("cases").EnumerateArray()
            .Select(c => new TableCase(
                c.GetProperty("id").GetString()!,
                c.GetProperty("planned").GetDecimal(),
                c.GetProperty("workedEntries").GetDecimal(),
                c.GetProperty("workedIntervals").EnumerateArray()
                    .Select(i => (i.GetProperty("start").GetString()!, i.GetProperty("end").GetString()!)).ToList(),
                c.GetProperty("customHours").GetDecimal(),
                c.GetProperty("rows").EnumerateArray()
                    .Select(r => new TableRow(
                        r.GetProperty("type").GetString()!,
                        r.GetProperty("stored").GetDecimal(),
                        r.GetProperty("allocated").GetDecimal(),
                        r.TryGetProperty("use", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetDecimal() : null))
                    .ToList()))
            .ToList();

    public static IEnumerable<object[]> CaseIds() => Cases().Select(c => new object[] { c.Id });

    public static IEnumerable<object[]> CaseIdsWithIntervals() =>
        Cases().Where(c => c.Intervals.Count > 0).Select(c => new object[] { c.Id });

    private static TableCase Case(string id) => Cases().Single(c => c.Id == id);

    private static IReadOnlyList<QuotaUseRow> UseRows(TableCase c) =>
        c.Rows.Select((r, i) => new QuotaUseRow(
            Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}"), r.Type, r.Stored, RecordedUse: 9.9m)).ToList();

    /// <summary>
    /// Kind N (<see cref="QuotaUseDeriver.DeriveDay"/>). Non-vacuity: the table is found, and every row of every case
    /// carries a <c>use</c> that is a number for the four quota codes (REF:51) and <c>null</c> for every other code;
    /// the five rows TASK-15003-T added are present. Red conditions: a row without its <c>use</c> (the
    /// column's absence reads as null), or a quota row whose <c>use</c> is null, or a non-quota row with a number.
    /// </summary>
    [Fact]
    public void Table_HoldsAUseForEveryRow_NumberForAQuotaCode_NullForTheRest()
    {
        var cases = Cases();
        Assert.True(cases.Count >= DayAllocationCaseTableTests.W0Ids.Length);
        foreach (var id in DayAllocationCaseTableTests.W0Ids.Concat(DayAllocationCaseTableTests.W2dIds))
            Assert.Contains(cases, c => c.Id == id); // S150 R-D64: and the W2d rows

        foreach (var c in cases)
            foreach (var r in c.Rows)
                Assert.True(
                    (r.Use is not null) == QuotaCodes.Contains(r.Type),
                    $"{c.Id}: {r.Type} use is {(r.Use is null ? "null" : r.Use.ToString())}");
    }

    /// <summary>
    /// Kind N. Each row of each case: the use the derivation gives equals the table's. Red conditions: M-7 as
    /// above; also a derivation that ignored the worked hours (the work-and-care row), that gave a whole-day
    /// row its allocated ÷ planned (the care and senior rows: 4.4 / 7.4 is not 1.0), or that left a row allocated 0
    /// at its recorded 9.9 (the zero-use, weekend and crowded-out rows).
    /// </summary>
    [Theory]
    [MemberData(nameof(CaseIds))]
    public void DeriveDay_EachRow_GetsTheTableUse(string id)
    {
        var c = Case(id);

        var uses = QuotaUseDeriver.DeriveDay(c.Planned, c.WorkedEntries, UseRows(c), c.CustomHours); // S150 R-D64: the row's custom

        Assert.Equal(c.Rows.Select(r => r.Use).ToList(), uses.ToList());
    }

    /// <summary>
    /// Kind N (<see cref="QuotaUseDeriver.WorkTimeDayHours"/>; AC-0.9, the Backend lane of REF:281). The same day with
    /// its work as clock periods instead of saved entries: the periods are measured the way the Skema save
    /// measures them (their minutes as hours, at 2 decimals) and the use is the table's again. For the entries
    /// 3.33 h / interval 09:00-12:20 row: 200 min = 3.3333 h, 3.33 h after rounding, so the vacation row's use is
    /// 4.07 / 7.4 = 0.55 either way. Red conditions: a worked figure that is not rounded to 2 decimals before the
    /// room is taken (4.0667 / 7.4 = 0.5496), or a use that differs between the two ways of stating the work.
    /// </summary>
    [Theory]
    [MemberData(nameof(CaseIdsWithIntervals))]
    public void DeriveDay_WorkGivenAsIntervals_GetsTheSameTableUse(string id)
    {
        var c = Case(id);
        var worked = QuotaUseDeriver.WorkTimeDayHours(c.Intervals);

        var uses = QuotaUseDeriver.DeriveDay(c.Planned, worked, UseRows(c), c.CustomHours); // S150 R-D64: the row's custom

        Assert.Equal(c.WorkedEntries, worked);
        Assert.Equal(c.Rows.Select(r => r.Use).ToList(), uses.ToList());
    }

    /// <summary>
    /// Kind N (the RQ-c rounding pin, AC-0.9). Entries 3.33 h and intervals 3.3333 h (200 minutes) give the same use,
    /// stated without the table: vacation 7.4 h stored on a 7.4 h day, room 7.4 - 3.33 = 4.07, use 4.07 / 7.4 = 0.55,
    /// whether the worked figure arrives as 3.33 or as the unrounded 3.3333. Red conditions: a derivation that
    /// takes the worked hours unrounded gives 4.0667 / 7.4 = 0.5496 for the second.
    /// </summary>
    [Fact]
    public void EntriesAndIntervals_AreRoundedAlike_SameUse()
    {
        IReadOnlyList<QuotaUseRow> vacation = [new(Guid.Empty, "VACATION", 7.4m, RecordedUse: 9.9m)];

        var fromEntries = QuotaUseDeriver.DeriveDay(7.4m, 3.33m, vacation);
        var fromIntervals = QuotaUseDeriver.DeriveDay(7.4m, 200m / 60m, vacation); // 3.3333...

        Assert.Multiple(
            () => Assert.Equal([0.55m], fromEntries.ToArray()),
            () => Assert.Equal([0.55m], fromIntervals.ToArray()));
    }

    /// <summary>
    /// Kind F (REF:148: "No covering profile: left as recorded"). With no planned hours known for the day (no
    /// dated profile covers it), a quota row keeps its recorded days and a non-quota row has no use. Red
    /// conditions: a derivation that treated the missing day as planned 0 would give 0 for the vacation row.
    /// </summary>
    [Fact]
    public void NoCoveringProfile_LeavesEveryQuotaRowAsRecorded()
    {
        IReadOnlyList<QuotaUseRow> rows =
        [
            new(Guid.Parse("00000000-0000-0000-0000-000000000001"), "VACATION", 3.7m, RecordedUse: 0.5m),
            new(Guid.Parse("00000000-0000-0000-0000-000000000002"), "SICK_DAY", 3.7m, RecordedUse: null),
        ];

        var uses = QuotaUseDeriver.DeriveDay(fullDayHours: null, worked: 2.0m, rows);

        Assert.Equal(new decimal?[] { 0.5m, null }, uses.ToArray());
    }

    /// <summary>
    /// Kind R (the classification, REF:128-129: "each class in <c>AbsenceClassification</c>'s order"; no code is
    /// neutral since S147). Every code of <see cref="AbsenceClassification"/> has a place in the allocation order:
    /// alone on a 3.7 h day with 7.4 h stored it is allocated the day (3.7), whereas a code with no place would be
    /// "neutral" and keep its 7.4. Red conditions: a code added to the classification that the allocation's class
    /// table does not place (it would keep its stored hours and this fact fails naming it).
    /// </summary>
    [Fact]
    public void EveryClassifiedCode_HasAPlaceInTheAllocationOrder()
    {
        Assert.NotEmpty(AbsenceClassification.InDeclarationOrder);
        foreach (var (code, _) in AbsenceClassification.InDeclarationOrder)
        {
            var result = DayAllocation.Allocate(3.7m, 0m, 0m, [new DayAllocationRow(code, 7.4m)]);

            Assert.True(result.Allocated[0] == 3.7m, $"{code} has no place in the allocation order: allocated {result.Allocated[0]}");
        }
    }
}
