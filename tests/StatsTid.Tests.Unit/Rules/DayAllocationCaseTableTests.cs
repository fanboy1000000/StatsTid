using System.Globalization;
using System.Text.Json;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15000-T (AC-0.2; the engine lane) - the shared day-allocation case table, schema 1.
///
/// <para>
/// <b>Plain language.</b> A day has a budget: its planned hours minus the hours worked. The day's
/// absences share it in a fixed order and whatever does not fit is clipped. One tracked JSON file,
/// <c>tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json</c>, holds worked days ("on a 7.0 h
/// day, 3.7 h sick and 3.7 h vacation give vacation 3.3 h") with the answer each must get. This class
/// checks the engine against every row three ways: the allocation function itself, the weekly core's
/// credit and flex difference for that one day, and the absence route's pay lines (each carries the
/// allocated hours; a row allocated 0 has no line). The Backend's vacation counter and the browser read
/// the same file, so the lanes cannot drift apart without one of them turning red.
/// </para>
///
/// <para>
/// <b>Expected values come from the spec</b> (r3.1 P-1's steps and the REF:274-275 rows), worked by
/// hand into the file, never read back from the code. The file's <c>fullDayOnlyFlag</c> is the
/// administrator's flag on a type's config: it has no effect on the allocation (only CARE_DAY and
/// SENIOR_DAY are whole-day, owner ruling D-A), so this lane does not pass it to the engine, which has
/// no such input; the row's <c>allocated</c> proves the flag changes nothing.
/// </para>
///
/// <para>
/// <b>Kind N</b> (names <see cref="DayAllocation"/> and <see cref="ClippedAbsence"/>, which this sprint
/// creates). Proved red by named mutations at the wave gate (a compile error is not RED): M-1 (a row is
/// granted its stored hours, no <c>min</c> against the room) turns red the rows where a day is too short
/// (the register day, the quota pair, sick-then-vacation, unpaid leave, the zero-use day, the entries
/// 3.33 row); M-2 (quota codes allocated before the other credit codes) turns red
/// <c>sick-then-vacation-on-7.0</c> and its reversed twin; M-3 (the whole-day set includes VACATION)
/// turns red <c>flagged-other-type-after-raise</c>; M-4 (worked hours not rounded to 2 dp) turns red
/// <c>entries-3.33-against-intervals-3.3333</c> (in <see cref="DayAllocationRoundingTests"/>); M-5 (the
/// absence rule emits a line for a row allocated 0) turns red the "no line" half for
/// <c>vacation-and-special-holiday-on-3.7</c> and <c>zero-use-day</c>; M-6 (unpaid leave reduces the norm
/// by its stored hours) turns red <c>unpaid-leave-bounded-after-credits</c>; 15000-T/M-7 (a whole-day code takes
/// <c>min(stored, room)</c>, not all the room) turns red <c>care-day-after-raise-to-40h</c>. The
/// non-vacuity fact is not mutation-proved (it fails only if the table is edited); <c>fits-day-unchanged</c>
/// is kind R (an existing behaviour kept: it passes before and after the sprint's change).
/// </para>
///
/// <para>
/// <b>The W2d rows</b> (S150 TASK-15050-T; P-2's "W2d adds"; r3.1 P-3 C3-R3, C3-R4, S1-5 RQ-f, S1-9 RQ-h): a paid customary
/// day given to everyone, a closure day and a day off the flex scheme. This lane hands the engine the row's custom as the
/// day's frozen customary day: <c>closure</c> true as a whole <c>CLOSURE_DAY</c>, else <c>customHours</c> above 0 as a
/// paid day off given to everyone of part <c>HOURS</c> at those hours (at fraction 1.0 its credit basis is exactly
/// <c>customHours</c>, the custom's own hours before the room clips it). It passes <c>onFlexScheme</c> as the piece's
/// membership (S150 R-5a-144; see below). Kind <b>R</b> on
/// this lane: the engine's customs are W2c's (TASK-15030) and TASK-15050 does not change them. Red conditions:
/// 15030-T/L-7 (the custom's credit passed to the allocation as 0) turns the four custom rows red (credit 0, and the
/// vacation under the custom allocated 7.4); 15030-T/L-4 (a closure day credited like a paid day) turns
/// <c>closure-day-empty</c> red.
/// </para>
///
/// <para>
/// <b>The norm, the daily cap and membership</b> (S150 R-5a-144 item 6; ADR-043 D1, D2, D6). The row's configuration is
/// built from its inputs, never from its answer: the weekly hours are <c>norm</c> x 5 (fraction 1.0), so the engine's
/// norm is the row's; where <c>planned</c> differs from <c>norm</c> the credit basis is <c>OFFICE_HOURS</c> with a
/// window on the day's weekday that long, so the engine plans the row's hours; <c>flexDailyCreditCapHours</c> is the
/// configuration's cap. The core then settles the day itself: on a flex-scheme day its delta is the capped difference
/// (<c>FlexBalanceRule</c>), which must equal <c>expectedDayDifference</c>. A day off the scheme is neither capped nor
/// totalled by payroll, so the engine forms no difference for it: the lane asserts that nothing is totalled (delta 0)
/// and that the day's own figures carry the uncapped worked hours and the credits; the row's
/// <c>expectedDayDifference</c> there is the screen's alone (the vitest lane). The allocation and the pay lines read the
/// same configuration and never the cap. Red conditions: a lane that feeds <c>planned</c> as the norm (15050-T/L-15)
/// turns <c>office-hours-whole-day-custom-empty</c> and its half-time form red; a core that ignored the cap would give
/// <c>over-the-daily-cap-on-flex-scheme</c> +7.6.
/// </para>
///
/// <para>
/// Red conditions: for each row, the allocation (index for index), the core's credited total, its day
/// difference and its clip list (every row allocated below its stored hours: stored X, credited the
/// allocation) and the pay lines (only rows allocated above 0, at the allocated hours) must equal the
/// row's values; a file that does not parse, is not schema 1 or lacks one of the W0 ids fails the
/// non-vacuity fact.
/// </para>
/// </summary>
public class DayAllocationCaseTableTests
{
    private static readonly DateOnly Day = new(2026, 9, 9); // a Wednesday, no public holiday

    internal static readonly string[] W0Ids =
    {
        "fits-day-unchanged",
        "register-day-7.4-on-7.0",
        "vacation-and-special-holiday-on-3.7",
        "sick-then-vacation-on-7.0",
        "vacation-listed-before-sick-on-7.0",
        "unpaid-leave-bounded-after-credits",
        "care-day-after-raise-to-40h",
        "zero-use-day",
        "entries-3.33-against-intervals-3.3333",
        "flagged-other-type-after-raise",
        // The five rows TASK-15003-T added (the review's table gaps; each also carries the Backend lane's use).
        "senior-day-after-raise-to-40h",
        "weekend-planned-0",
        "care-day-shares-day-with-work",
        "care-day-after-sick-on-7.4",
        "senior-day-crowded-out-by-sick",
    };

    /// <summary>The six rows TASK-15050-T added (W2d): the customary day, the closure day and the off-scheme day.</summary>
    internal static readonly string[] W2dIds =
    {
        "whole-day-custom-3h-typed",
        "custom-3.7-with-5h-typed",
        "whole-day-custom-work-cleared",
        "closure-day-empty",
        "off-scheme-day-8h-on-7.4",
        "vacation-under-whole-day-custom",
    };

    /// <summary>The rows the R-5a-144 fix pass added: the day's norm and the daily flex credit cap, and the cap meeting a
    /// credit on one day (the last two).</summary>
    internal static readonly string[] CapAndNormIds =
    {
        "office-hours-whole-day-custom-empty",
        "office-hours-whole-day-custom-empty-half-time",
        "over-the-daily-cap-on-flex-scheme",
        "over-the-daily-cap-off-scheme",
        "office-hours-capped-work-with-custom",
        "office-hours-capped-work-with-vacation",
    };

    public static IEnumerable<object[]> CaseIds() =>
        W0Ids.Concat(W2dIds).Concat(CapAndNormIds).Select(id => new object[] { id }); // S150 R-5a-144: and the six norm and cap rows

    /// <summary>
    /// Kind N. Red conditions: the table missing, not schema 1, or short of a W0 row (including a
    /// renamed or deleted row) fails the fact, so the theories below cannot pass by finding nothing.
    /// </summary>
    [Fact]
    public void Table_IsFound_IsSchema1_AndHoldsTheW0Rows()
    {
        var table = ReadTable();

        var ids = table.GetProperty("cases").EnumerateArray()
            .Select(c => c.GetProperty("id").GetString()!).ToList();

        Assert.Equal(1, table.GetProperty("schema").GetInt32());
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        foreach (var id in W0Ids)
            Assert.Contains(id, ids);
    }

    /// <summary>
    /// S150 TASK-15050-T, kind N (the table's W2d rows; P-2). Red conditions: a W2d row missing or renamed, or its W2d inputs
    /// not as the brief states them (the closure flag on the closure day only, the off-scheme flag on the off-scheme day
    /// only, a custom's own hours on the four custom rows), fails the fact, so the theories cannot pass by reading a W2d
    /// row with its W2d input lost.
    /// </summary>
    [Fact]
    public void Table_HoldsTheW2dRows_WithTheirW2dInputs()
    {
        var all = ReadTable().GetProperty("cases").EnumerateArray()
            .ToDictionary(c => c.GetProperty("id").GetString()!, c => c, StringComparer.Ordinal);

        foreach (var id in W2dIds)
            Assert.True(all.ContainsKey(id), $"the W2d row {id} is missing");
        // S150 R-5a-144: the lists below are over the six W2d rows only; later rows carry W2d inputs of their own.
        var cases = all.Where(c => W2dIds.Contains(c.Key)).ToList();
        Assert.Equal(
            ["closure-day-empty"],
            cases.Where(c => c.Value.GetProperty("closure").GetBoolean()).Select(c => c.Key).ToList());
        Assert.Equal(
            ["off-scheme-day-8h-on-7.4"],
            cases.Where(c => !c.Value.GetProperty("onFlexScheme").GetBoolean()).Select(c => c.Key).ToList());
        Assert.Equal(
            [("whole-day-custom-3h-typed", 7.4m), ("custom-3.7-with-5h-typed", 3.7m), ("whole-day-custom-work-cleared", 7.4m),
             ("vacation-under-whole-day-custom", 7.4m)],
            cases.Where(c => c.Value.GetProperty("customHours").GetDecimal() > 0m)
                .Select(c => (c.Key, c.Value.GetProperty("customHours").GetDecimal())).ToList());
    }

    /// <summary>
    /// S150 R-5a-144 item 6, kind N (the table's norm and cap rows). Red conditions: one of the six rows missing, or its
    /// norm or cap input lost (the two office-hours rows' norm below their planned hours; the cap of 13 on both cap rows,
    /// on and off the scheme; the cap of 7.4 on the two rows where it meets a credit), fails the fact, so the theories
    /// cannot pass on a row whose new input fell back to its default. The last two rows must also be days where the cap
    /// changes the room: worked above the cap and below the planned hours, with a custom or an absence to credit.
    /// </summary>
    [Fact]
    public void Table_HoldsTheNormAndCapRows_WithTheirInputs()
    {
        var rows = CapAndNormIds.Select(Case).ToList();

        Assert.Equal(
            [(8.0m, 7.4m, (decimal?)null, true), (3.75m, 3.7m, null, true), (7.4m, 7.4m, 13m, true), (7.4m, 7.4m, 13m, false),
             (8.0m, 7.4m, 7.4m, true), (8.0m, 7.4m, 7.4m, true)], // S150 R-5a-144: and the cap meeting a credit
            rows.Select(r => (r.Planned, r.Norm, r.FlexDailyCreditCapHours, r.OnFlexScheme)).ToList());
        Assert.All(rows.TakeLast(2), r =>
        {
            Assert.InRange(r.WorkedEntries, r.FlexDailyCreditCapHours!.Value + 0.01m, r.Planned - 0.01m);
            Assert.True(r.CustomHours > 0m || r.Rows.Count > 0, $"{r.Id} has nothing to credit");
        });
    }

    /// <summary>
    /// Kind N (<see cref="DayAllocation.Allocate"/>). Red conditions: M-1 (row granted its stored
    /// hours), M-2 (quota before other credit codes), M-3 (whole-day set includes VACATION), M-6 (unpaid
    /// leave takes its stored hours) and 15000-T/M-7 (a whole-day code takes min(stored, room), not the room) each
    /// turn named rows red; M-4 does not (this theory passes the entries figure, 3.33; the rounding facts
    /// carry M-4). One assertion compares the row's allocated list, index for index, with the table's.
    /// </summary>
    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Allocate_EachRow_GetsTheTableAllocation(string id)
    {
        var c = Case(id);

        var result = DayAllocation.Allocate(c.Planned, c.WorkedEntries, c.CustomHours, c.Allocation);

        Assert.Equal(c.Rows.Select(r => r.Allocated).ToList(), result.Allocated.ToList());
        // S150 R-D64 (P-2's W2d rows): the custom's credited hours are the row's credited total less its paid rows'
        // allocation (0 on every row without a custom, as before).
        Assert.Equal(ExpectedCustomCredited(c), result.CustomCredited);
    }

    /// <summary>
    /// Kind N (the weekly core's per-day credit: <c>ClippedAbsences</c> and the allocation behind
    /// <c>AbsenceNormCredits</c>). Red conditions: M-1, M-2, M-3, M-6 as above; the credited total, the
    /// flex difference (worked + credits - (norm - unpaid-leave reduction)) and the clip list must equal
    /// the table's, so a core that credited stored hours, or bounded unpaid leave wrongly, or named a row
    /// wrongly, fails.
    /// </summary>
    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Core_PerDayCredit_DifferenceAndClipList_MatchTheTable(string id)
    {
        var c = Case(id);

        var core = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            "EMP-S150", Day, Day, null,
            // S150 R-5a-144: the row's norm, planned hours and cap (ConfigFor), and its membership.
            [new ResolvedPiece(Day, Day, 1.0m, ConfigFor(c)) { OnFlexScheme = c.OnFlexScheme }],
            Entries(c),
            Absences(c),
            0m)
        {
            CustomaryDays = Customs(c), // S150 R-D64 (P-2's W2d rows): the row's custom, if any
        });

        if (c.OnFlexScheme)
        {
            Assert.Multiple(
                () => Assert.Equal(c.ExpectedCreditedTotal, core.Flex.AbsenceNormCredits),
                () => Assert.Equal(c.ExpectedDayDifference, core.Flex.Delta),
                () => Assert.Equal(ExpectedClipped(c), core.ClippedAbsences.ToList()));
            return;
        }

        // S150 R-5a-144: off the scheme payroll totals nothing and caps nothing; the day keeps its own figures.
        var day = Assert.Single(core.FlexDays);
        Assert.Multiple(
            () => Assert.Equal(0m, core.Flex.Delta),
            () => Assert.Equal(0m, core.Flex.AbsenceNormCredits),
            () => Assert.False(day.OnFlexScheme),
            () => Assert.Equal(c.WorkedEntries, day.Worked),
            () => Assert.Equal(c.ExpectedCreditedTotal, day.Credits),
            () => Assert.Equal(c.Norm, day.Norm),
            () => Assert.Equal(ExpectedClipped(c), core.ClippedAbsences.ToList()));
    }

    /// <summary>
    /// Kind N (<c>AbsenceRule.Evaluate</c> with config and entries). Red conditions: M-1 (stored hours on
    /// the line), M-2, M-6 and M-5 (a 0-hour line for a row allocated 0): the lines must be exactly the
    /// rows allocated above 0, in the rows' order, each at its allocated hours, each typed by the stored
    /// code.
    /// </summary>
    [Theory]
    [MemberData(nameof(CaseIds))]
    public void AbsenceRule_Lines_CarryAllocatedHours_AndNoLineForARowAllocatedZero(string id)
    {
        var c = Case(id);

        var result = AbsenceRule.Evaluate(
            Profile(), Absences(c), Day, Day, ConfigFor(c), Entries(c), Customs(c)); // S150 R-D64: the row's custom; R-5a-144: its configuration

        var expected = c.Rows.Where(r => r.Allocated > 0m).Select(r => (r.Type, r.Allocated)).ToList();
        Assert.Equal(expected, result.LineItems.Select(l => (l.TimeType, l.Hours)).ToList());
    }

    // ---------------------------------------------------------------------------------------------
    // The table
    // ---------------------------------------------------------------------------------------------

    internal sealed record Row(string Type, decimal Stored, bool FullDayOnlyFlag, decimal Allocated);

    internal sealed record CaseRow(
        string Id,
        decimal Planned,
        decimal WorkedEntries,
        IReadOnlyList<(TimeOnly Start, TimeOnly End)> WorkedIntervals,
        decimal CustomHours,
        bool Closure,
        IReadOnlyList<Row> Rows,
        decimal ExpectedCreditedTotal,
        decimal ExpectedDayDifference,
        decimal Norm,
        bool OnFlexScheme,
        decimal? FlexDailyCreditCapHours)
    {
        /// <summary>The rows as the allocation function takes them.</summary>
        public IReadOnlyList<DayAllocationRow> Allocation =>
            Rows.Select(r => new DayAllocationRow(r.Type, r.Stored)).ToList();

        /// <summary>Hours of the clock periods: minutes / 60, unrounded (the allocation rounds).</summary>
        public decimal WorkedIntervalHours =>
            WorkedIntervals.Sum(i => (decimal)(i.End - i.Start).TotalMinutes) / 60m;
    }

    internal static CaseRow Case(string id)
    {
        var node = ReadTable().GetProperty("cases").EnumerateArray()
            .Single(c => c.GetProperty("id").GetString() == id);

        return new CaseRow(
            id,
            node.GetProperty("planned").GetDecimal(),
            node.GetProperty("workedEntries").GetDecimal(),
            node.GetProperty("workedIntervals").EnumerateArray()
                .Select(i => (Time(i, "start"), Time(i, "end"))).ToList(),
            node.GetProperty("customHours").GetDecimal(),
            node.GetProperty("closure").GetBoolean(),
            node.GetProperty("rows").EnumerateArray()
                .Select(r => new Row(
                    r.GetProperty("type").GetString()!,
                    r.GetProperty("stored").GetDecimal(),
                    r.GetProperty("fullDayOnlyFlag").GetBoolean(),
                    r.GetProperty("allocated").GetDecimal()))
                .ToList(),
            node.GetProperty("expectedCreditedTotal").GetDecimal(),
            node.GetProperty("expectedDayDifference").GetDecimal(),
            // S150 R-5a-144: the optional norm (default the planned hours) and cap (default none), and membership.
            node.TryGetProperty("norm", out var norm) ? norm.GetDecimal() : node.GetProperty("planned").GetDecimal(),
            node.GetProperty("onFlexScheme").GetBoolean(),
            node.TryGetProperty("flexDailyCreditCapHours", out var cap) && cap.ValueKind == JsonValueKind.Number
                ? cap.GetDecimal()
                : null);
    }

    private static List<ClippedAbsence> ExpectedClipped(CaseRow c) =>
        c.Rows
            .Where(r => r.Allocated < r.Stored)
            .Select(r => new ClippedAbsence
            {
                Date = Day,
                AbsenceType = r.Type,
                Stored = r.Stored,
                Credited = r.Allocated,
            })
            .OrderBy(x => x.AbsenceType, StringComparer.Ordinal)
            .ThenByDescending(x => x.Stored)
            .ThenByDescending(x => x.Credited)
            .ToList();

    /// <summary>
    /// The custom's credited hours the row implies: its credited total (paid absences and the custom) less what its paid
    /// rows are allocated; unpaid leave is not in the credited total (the schema note).
    /// </summary>
    private static decimal ExpectedCustomCredited(CaseRow c) =>
        c.ExpectedCreditedTotal - c.Rows.Where(r => r.Type != "LEAVE_WITHOUT_PAY").Sum(r => r.Allocated);

    /// <summary>
    /// The row's customary day as the engine takes it (the class remark): a whole closure day, or a paid day off given to
    /// everyone of part HOURS at the row's own custom hours; null for a row with neither.
    /// </summary>
    private static List<FrozenCustomaryDay>? Customs(CaseRow c) =>
        c.Closure
            ? [new FrozenCustomaryDay(Day, "CLOSURE_DAY", "WHOLE_DAY", null, null, null)]
            : c.CustomHours > 0m
                ? [new FrozenCustomaryDay(Day, "PAID_DAY_OFF", "HOURS", null, c.CustomHours, "GIVEN_TO_ALL")]
                : null;

    /// <summary>
    /// The row's configuration (the class remark): weekly hours <c>norm</c> x 5 at fraction 1.0; where <c>planned</c> differs
    /// from <c>norm</c>, the credit basis <c>OFFICE_HOURS</c> with a window on the day's weekday of <c>planned</c> hours
    /// from 08:00; the row's daily flex credit cap, if any.
    /// </summary>
    private static AgreementRuleConfig ConfigFor(CaseRow c)
    {
        var config = EngineConfigRequests.With(
            EngineConfigRequests.Config("HK", "OK26"), nameof(AgreementRuleConfig.WeeklyNormHours), c.Norm * 5m);
        if (c.Planned != c.Norm)
        {
            var start = new TimeOnly(8, 0);
            config = EngineConfigRequests.With(
                EngineConfigRequests.With(config, nameof(AgreementRuleConfig.PaidAbsenceCreditBasis), "OFFICE_HOURS"),
                nameof(AgreementRuleConfig.OfficeHours),
                new List<OfficeHoursWindow> { new(Day.DayOfWeek, start, start.Add(TimeSpan.FromHours((double)c.Planned))) });
        }
        return c.FlexDailyCreditCapHours is { } cap
            ? EngineConfigRequests.With(config, nameof(AgreementRuleConfig.FlexDailyCreditCapHours), cap)
            : config;
    }

    private static EmploymentProfile Profile() => new()
    {
        EmployeeId = "EMP-S150",
        AgreementCode = "HK",
        OkVersion = "OK26",
        EmploymentCategory = "Standard",
    };

    private static List<TimeEntry> Entries(CaseRow c) =>
        c.WorkedEntries > 0m
            ? [new TimeEntry { EmployeeId = "EMP-S150", Date = Day, Hours = c.WorkedEntries, AgreementCode = "HK", OkVersion = "OK26" }]
            : [];

    private static List<AbsenceEntry> Absences(CaseRow c) =>
        c.Rows.Select(r => new AbsenceEntry
        {
            EmployeeId = "EMP-S150",
            Date = Day,
            AbsenceType = r.Type,
            Hours = r.Stored,
            AgreementCode = "HK",
            OkVersion = "OK26",
        }).ToList();

    private static TimeOnly Time(JsonElement node, string name) =>
        TimeOnly.ParseExact(node.GetProperty(name).GetString()!, "HH:mm", CultureInfo.InvariantCulture);

    internal static JsonElement ReadTable()
    {
        var path = Path.Combine(LocateRepoRoot(), "tests", "StatsTid.Tests.Unit", "TestData", "day-allocation-cases.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    /// <summary>Walk up from the test bin output to the repo root (the directory holding a .sln).</summary>
    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (dir.GetFiles("*.sln").Length > 0)
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException(
            "Could not locate repository root (directory containing *.sln) from test bin output. " +
            $"Searched upward from: {AppContext.BaseDirectory}");
    }
}
