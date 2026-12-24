using System.Net;
using System.Text.Json;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S157 TASK-15704-T: the save's new answer (PLAN-s157 contract K2; REF criterion 17c, server half). Beside
/// <c>saved</c> the answer holds <c>days</c>: the days this save changed, ascending, each once, each with its absences
/// as stored after the save (date, type, hours, vacation days), and no other days. Vacation days are literals: the
/// employee is full time on 37 h, so a weekday is 7.4 h and 7.4 h of VACATION is 1 day, 3.7 h is 3.7 / 7.4 = 0.5.
/// Dates: June 2026 weekdays (the pinned clock is Monday 1 June). Docker-gated: <b>CI-pending</b>.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SaveAnswerTests : SkemaCellClearTestBase, IClassFixture<SkemaCellClearFixture>
{
    public SaveAnswerTests(SkemaCellClearFixture fx) : base(fx) { }

    private sealed record Absence(string Date, string Type, decimal Hours, decimal? Feriedage);

    private async Task<(int Saved, (string Date, Absence[] Absences)[] Days)> PostAsync(
        string emp, object body, HttpClient? client = null)
    {
        var root = await RefusalAsync(await PostSaveAsync(client ?? EmployeeClient(emp), emp, body), HttpStatusCode.OK);
        Assert.True(root.TryGetProperty("days", out var days), $"the save's answer has no days: {root}");
        Assert.Equal(new[] { "days", "saved" }, Keys(root));
        var read = days.EnumerateArray().Select(day =>
        {
            Assert.Equal(new[] { "absences", "date" }, Keys(day));
            var absences = day.GetProperty("absences").EnumerateArray().Select(a =>
            {
                Assert.Equal(new[] { "absenceType", "date", "feriedage", "hours" }, Keys(a));
                return new Absence(
                    a.GetProperty("date").GetString()!, a.GetProperty("absenceType").GetString()!,
                    a.GetProperty("hours").GetDecimal(),
                    a.GetProperty("feriedage").ValueKind == JsonValueKind.Null ? null : a.GetProperty("feriedage").GetDecimal());
            }).OrderBy(a => a.Type, StringComparer.Ordinal).ToArray();
            return (day.GetProperty("date").GetString()!, absences);
        }).ToArray();
        return (root.GetProperty("saved").GetInt32(), read);
    }

    private static string[] Keys(JsonElement element) =>
        element.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    private static void AssertDays((string Date, Absence[] Absences)[] actual, params (DateOnly Date, Absence[] Absences)[] expected)
    {
        Assert.Equal(expected.Select(d => D(d.Date)).ToArray(), actual.Select(d => d.Date).ToArray());
        for (var i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i].Absences, actual[i].Absences);
    }

    private static Absence Vacation(DateOnly day, decimal hours, decimal days) => new(D(day), "VACATION", hours, days);

    /// <summary>Entries and clock times posted out of date order, two cells on one day: each touched day once, ascending,
    /// with an empty absence list.
    /// Red conditions: "the save's answer has no days". Mutation: days in posted order, or one per cell.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task TouchedDays_AscendingEachOnce_WithoutAbsences()
    {
        var emp = await SeedEmployeeAsync();

        var answer = await PostAsync(emp, Save(
            workTime: new[] { (Wed10, "08:00", "15:24") },
            entries: new[] { (Tue9, "PRJ-1", 3.0m), (Tue9, "PRJ-A", 1.0m), (Mon8, "PRJ-1", 2.0m) }));

        Assert.Equal(4, answer.Saved);
        AssertDays(answer.Days, (Mon8, []), (Tue9, []), (Wed10, []));
    }

    /// <summary>The posted absences come back as stored with their vacation days (none for a sick day), replacing the
    /// cell's earlier row; a vacation on an untouched day is not in the answer.
    /// Red conditions: "the save's answer has no days". Mutations: the whole month's absences returned; superseded rows
    /// returned; the answer built from the posted body (no vacation days).</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task AbsencesOfTouchedDays_AsStored_AndNoOtherDays()
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(absences: new[] { (Mon8, "VACATION", 7.4m), (Fri12, "VACATION", 3.7m) }), "earlier days");

        var answer = await PostAsync(emp, Save(absences: new[] { (Mon8, "VACATION", 3.7m), (Tue9, "SICK_DAY", 7.4m) }));

        AssertDays(answer.Days,
            (Mon8, [Vacation(Mon8, 3.7m, 0.5m)]),
            (Tue9, [new Absence(D(Tue9), "SICK_DAY", 7.4m, null)]));
    }

    /// <summary>Working time stored on a day with a vacation row: the answer holds that row though the save did not post
    /// it (3.7 h vacation, 3.7 h of work, 3.7 + 3.7 = 7.4).
    /// Red conditions: "the save's answer has no days". Mutation: only posted absences returned.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task WorkingTimeOnAVacationDay_AnswersTheRowOfThatDay()
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(absences: new[] { (Mon8, "VACATION", 3.7m) }), "half a day of vacation");

        var answer = await PostAsync(emp, Save(workTime: new[] { (Mon8, "08:00", "11:42") }));

        AssertDays(answer.Days, (Mon8, [Vacation(Mon8, 3.7m, 0.5m)]));
    }

    /// <summary>The answer is read after the save's last write: the stored vacation days are set by hand to 0.25 (they
    /// stand for a row the save revalues), the save of working time on that day revalues the row to 0.5 and answers 0.5,
    /// which is what is stored.
    /// Red conditions: "the save's answer has no days". Mutation: the absences read before the revaluation.</summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task RevaluedByThisSave_AnswersTheNewVacationDays()
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(absences: new[] { (Mon8, "VACATION", 3.7m) }), "half a day of vacation");
        await ExecAsync("UPDATE absences_projection SET feriedage = 0.25 WHERE employee_id = @e", ("e", emp));

        var answer = await PostAsync(emp, Save(workTime: new[] { (Mon8, "08:00", "11:42") }));

        AssertDays(answer.Days, (Mon8, [Vacation(Mon8, 3.7m, 0.5m)]));
        Assert.Equal(0.5m, Assert.Single(await AbsencesAsync(emp), r => r.SupersededBy is null).Feriedage);
    }

    /// <summary>A cleared absence leaves its day with an empty list; a clear of nothing touches nothing, and its day is
    /// not listed. HR saving on behalf answers the same shape.
    /// Red conditions: "the save's answer has no days". Mutations: the retired row returned; a clear of nothing listed.
    /// </summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClearedAbsence_EmptyList_ClearOfNothing_NotListed(bool onBehalf)
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(absences: new[] { (Mon8, "VACATION", 7.4m) }), "the absence to clear");
        var client = onBehalf ? ClientFor("hr_s157", StatsTidRoles.LocalHR, Org) : EmployeeClient(emp);

        var answer = await PostAsync(emp, Save(
            clearAbsences: new[] { (Mon8, "VACATION") },
            clearEntries: new[] { (Wed10, "PRJ-1") },
            clearWorkTime: new[] { Thu11 }), client);

        Assert.Equal(0, answer.Saved);
        AssertDays(answer.Days, (Mon8, []));
    }

    /// <summary>Nothing touched: <c>days</c> is an empty list, for a body with no cells and for clears of empty cells.
    /// Red conditions: "the save's answer has no days". Mutation: days taken from the posted clears.</summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NothingTouched_EmptyDays(bool withEmptyClears)
    {
        var emp = await SeedEmployeeAsync();
        var body = withEmptyClears
            ? Save(clearEntries: new[] { (Wed10, "PRJ-1") }, clearAbsences: new[] { (Wed10, "VACATION") }, clearWorkTime: new[] { Wed10 })
            : Save();

        var answer = await PostAsync(emp, body);

        Assert.Equal(0, answer.Saved);
        Assert.Empty(answer.Days);
    }
    /// <summary>A day that keeps its absence while its project hours, or its clock times, are cleared is in the answer with
    /// that absence (3.7 h of vacation = 0.5 day beside 3.7 h of work).
    /// Red conditions: "the save's answer has no days". Mutation: a day touched only by clears answers an empty list
    /// (only posted absences returned), or is not listed.</summary>
    [Theory]
    [Trait("S157", "RED")]
    [InlineData("hours")]
    [InlineData("clock")]
    public async Task ClearedWorkOnAnAbsenceDay_AnswersTheAbsenceThatStays(string what)
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, what == "hours"
            ? Save(absences: new[] { (Mon8, "VACATION", 3.7m) }, entries: new[] { (Mon8, "PRJ-1", 3.7m) })
            : Save(absences: new[] { (Mon8, "VACATION", 3.7m) }, workTime: new[] { (Mon8, "08:00", "11:42") }),
            "half a day of vacation and half a day of work");

        var answer = await PostAsync(emp, what == "hours"
            ? Save(clearEntries: new[] { (Mon8, "PRJ-1") })
            : Save(clearWorkTime: new[] { Mon8 }));

        AssertDays(answer.Days, (Mon8, [Vacation(Mon8, 3.7m, 0.5m)]));
    }

    /// <summary>A refused save answers no days and leaves everything as it was: one request posts hours on Tuesday, clears
    /// a sick day on Monday and posts a whole vacation day on Wednesday, which already holds 7.4 h of work (the paid
    /// absence day bound). Entries, absences, work time, events and audit rows are compared whole.
    /// Mutation: the save commits what it wrote before the refusal, or answers <c>days</c> beside the refusal.</summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task RefusedSave_NoDays_AndNothingChanged()
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(
            absences: new[] { (Mon8, "SICK_DAY", 7.4m) },
            entries: new[] { (Wed10, "PRJ-1", 7.4m) },
            workTime: new[] { (Wed10, "08:00", "15:24") }), "a sick day and a worked day");
        var before = await StoredStateAsync(emp);

        var rsp = await PostSaveAsync(EmployeeClient(emp), emp, Save(
            entries: new[] { (Tue9, "PRJ-1", 2.0m) },
            absences: new[] { (Wed10, "VACATION", 7.4m) },
            clearAbsences: new[] { (Mon8, "SICK_DAY") }));

        var refusal = await RefusalAsync(rsp, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("paid-absence-day-bound", refusal.GetProperty("kind").GetString());
        Assert.False(refusal.TryGetProperty("days", out _), $"a refused save answers days: {refusal}");
        Assert.Equal(before, await StoredStateAsync(emp));
    }

}
