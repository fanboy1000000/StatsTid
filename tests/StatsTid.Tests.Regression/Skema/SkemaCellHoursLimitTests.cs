using System.Net;
using System.Text.Json;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210 (w0.md ruling 26): one Skema cell holds at most 24 hours. "730" typed for 7:30 is refused with
/// 400 <c>skema_cell_hours_over_24</c> naming the cell, and the whole save stores nothing. Exactly 24 is allowed.
///
/// <para>S155 / 15506 (ruling 18): the lower end. A cell is judged as it is stored, rounded to four decimals with a
/// half rounded up; what would be stored as 0 is refused with <c>skema_cell_hours_not_positive</c>, because payroll
/// counts a stored 0 as a full absence day while Skema shows none.</para>
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "RED")]
public sealed class SkemaCellHoursLimitTests : SkemaCellClearTestBase, IClassFixture<SkemaCellClearFixture>
{
    public SkemaCellHoursLimitTests(SkemaCellClearFixture fx) : base(fx) { }

    /// <summary><b>Red conditions</b>: without the limit the save answers 200 and stores both cells.</summary>
    [Theory]
    [InlineData("24.01")]
    [InlineData("730")]
    public async Task ProjectCellOver24_Is400NamingTheCell_AndStoresNothing(string hours)
    {
        var over = decimal.Parse(hours, System.Globalization.CultureInfo.InvariantCulture);

        var body = await AssertRefusedAsync(Save(entries: new[] { (Tue9, "PRJ-1", 7.5m), (Mon8, "PRJ-1", over) }), over);

        Assert.Equal("PRJ-1", body.GetProperty("projectCode").GetString());
    }

    /// <summary>
    /// The day's planned hours cap an absence too, but only where a dated profile covers the day, so the limit
    /// stands on the cell itself.
    ///
    /// <para><b>Red conditions</b>: without the limit the day with a profile answers 422 ("Total absence hours exceed
    /// norm day"), and the day without one 200, storing 740 hours.</para>
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AbsenceCellOver24_Is400NamingTheCell_AndStoresNothing(bool profileCoversTheDay)
    {
        var body = await AssertRefusedAsync(
            Save(absences: new[] { (Mon8, "SICK_DAY", 740m) }), 740m, profileCoversTheDay);

        Assert.Equal("SICK_DAY", body.GetProperty("absenceType").GetString());
    }

    /// <summary><b>Red conditions</b> (mutation): refuse at 24 as well; 400 where 200 is expected.</summary>
    [Fact]
    public async Task ProjectCellOfExactly24_IsStored()
    {
        var emp = await SeedEmployeeAsync();

        await SaveOkAsync(emp, Save(entries: new[] { (Mon8, "PRJ-1", 24m) }), "24 hours");

        Assert.Equal(24m, Assert.Single(await EntriesAsync(emp)).Hours);
    }

    /// <summary>
    /// An absence of exactly 24 passes the limit and meets the day's own cap, 7,4 h.
    ///
    /// <para><b>Red conditions</b> (mutation): refuse at 24 as well; 400 where 422 is expected.</para>
    /// </summary>
    [Fact]
    public async Task AbsenceCellOfExactly24_IsLeftToTheDaysCap()
    {
        var emp = await SeedEmployeeAsync();

        var body = await RefusalAsync(
            await PostSaveAsync(EmployeeClient(emp), emp, Save(absences: new[] { (Mon8, "SICK_DAY", 24m) })),
            HttpStatusCode.UnprocessableEntity);

        Assert.Equal("Total absence hours exceed norm day", body.GetProperty("error").GetString());
    }

    /// <summary><b>Red conditions</b>: hours judged as posted pass and are stored as 0.0000; "expected 400, got 200".
    /// The same under deliberate error M3 (judged before rounding).</summary>
    [Theory]
    [Trait("S155", "RED")]
    [InlineData("entry")]
    [InlineData("absence")]
    public async Task CellThatWouldBeStoredAsZero_Is400NamingTheCell_AndStoresNothing(string cell)
    {
        var emp = await SeedEmployeeAsync();
        var before = await StoredStateAsync(emp);

        var body = await RefusalAsync(
            await PostSaveAsync(EmployeeClient(emp), emp, TinyCell(cell, 0.000049m)), HttpStatusCode.BadRequest);

        Assert.Equal("skema_cell_hours_not_positive", body.GetProperty("error").GetString());
        Assert.Equal(D(Mon8), body.GetProperty("date").GetString());
        if (cell == "entry")
            Assert.Equal("PRJ-1", body.GetProperty("projectCode").GetString());
        else
            Assert.Equal("SICK_DAY", body.GetProperty("absenceType").GetString());
        Assert.Equal("Timer for 08-06-2026 skal være større end 0.", body.GetProperty("message").GetString());
        Assert.Equal(before, await StoredStateAsync(emp));
    }

    /// <summary>
    /// The smallest value that survives the column's rounding is kept, as 0.0001.
    ///
    /// <para><b>Red conditions</b> (mutation): judge with <c>Math.Round</c>'s default, which rounds 0.00005 to 0;
    /// 400 where 200 is expected.</para>
    /// </summary>
    [Theory]
    [Trait("S155", "GUARD")]
    [InlineData("entry")]
    [InlineData("absence")]
    public async Task CellOfHalfTheSmallestStep_IsStoredAsOneStep(string cell)
    {
        var emp = await SeedEmployeeAsync();

        await SaveOkAsync(emp, TinyCell(cell, 0.00005m), "0.00005 hours");

        var stored = cell == "entry"
            ? Assert.Single(await EntriesAsync(emp)).Hours
            : Assert.Single(await AbsencesAsync(emp)).Hours;
        Assert.Equal(0.0001m, stored);
    }

    private static Dictionary<string, object> TinyCell(string cell, decimal hours) => cell == "entry"
        ? Save(entries: new[] { (Mon8, "PRJ-1", hours) })
        : Save(absences: new[] { (Mon8, "SICK_DAY", hours) });

    private async Task<JsonElement> AssertRefusedAsync(object save, decimal hours, bool profileCoversTheDay = true)
    {
        var emp = await SeedEmployeeAsync();
        if (!profileCoversTheDay)
            await ExecAsync("DELETE FROM employee_profiles WHERE employee_id = @e", ("e", emp));
        var before = await StoredStateAsync(emp);

        var body = await RefusalAsync(await PostSaveAsync(EmployeeClient(emp), emp, save), HttpStatusCode.BadRequest);

        Assert.Equal("skema_cell_hours_over_24", body.GetProperty("error").GetString());
        Assert.Equal(D(Mon8), body.GetProperty("date").GetString());
        Assert.Equal(hours, body.GetProperty("hours").GetDecimal());
        Assert.Equal("Timer for 08-06-2026 kan højst være 24.", body.GetProperty("message").GetString());
        Assert.Equal(before, await StoredStateAsync(emp));
        return body;
    }
}
