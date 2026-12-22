using System.Net;
using System.Text.Json;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210 (w0.md ruling 26): one Skema cell holds at most 24 hours. "730" typed for 7:30 is refused with
/// 400 <c>skema_cell_hours_over_24</c> naming the cell, and the whole save stores nothing. Exactly 24 is allowed.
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
    /// <para><b>Red conditions</b>: without the limit this day, which has a profile, answers 422
    /// ("Total absence hours exceed norm day").</para>
    /// </summary>
    [Fact]
    public async Task AbsenceCellOver24_Is400NamingTheCell_AndStoresNothing()
    {
        var body = await AssertRefusedAsync(Save(absences: new[] { (Mon8, "SICK_DAY", 740m) }), 740m);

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

    private async Task<JsonElement> AssertRefusedAsync(object save, decimal hours)
    {
        var emp = await SeedEmployeeAsync();
        var before = await StoredStateAsync(emp);

        var body = await RefusalAsync(await PostSaveAsync(EmployeeClient(emp), emp, save), HttpStatusCode.BadRequest);

        Assert.Equal("skema_cell_hours_over_24", body.GetProperty("error").GetString());
        Assert.Equal(D(Mon8), body.GetProperty("date").GetString());
        Assert.Equal(hours, body.GetProperty("hours").GetDecimal());
        Assert.Equal("Timer for 08-06-2026 kan højst være 24.", body.GetProperty("message").GetString());
        Assert.Equal(before, await StoredStateAsync(emp));
        Assert.Empty(await EntriesAsync(emp));
        Assert.Empty(await AbsencesAsync(emp));
        return body;
    }
}
