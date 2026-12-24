namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// S157 / TASK-15703 (ruling 96: <c>earliestDate</c> is the LATER of the current line's start and the earliest free
/// day). The earliest free day can only be the later one when a closed line overlaps the open one, which the product
/// cannot write and the database rule <c>reporting_lines_no_overlap</c> (contract K6) refuses. The test therefore
/// drops that rule in a database of its own and writes such a row by hand.
/// </summary>
[Trait("Category", "Docker")]
public sealed class ApproverLineOverlappingRowsTests : IClassFixture<ApproverLineFixture>
{
    private readonly ApproverLineFixture _f;

    public ApproverLineOverlappingRowsTests(ApproverLineFixture fixture) => _f = fixture;

    /// <summary>
    /// <b>RED.</b> The open line starts 1 February; a hand-made closed line ends 1 April. A start before both is
    /// refused with 1 April. Only the date is asserted: the ruling does not say which of the two texts applies here.
    /// <para><b>Red conditions.</b> Today: "Expected 409, got 400". Mutation: the current line's start is named
    /// without comparing it with the free day (<c>earliestDate</c> reads 2026-02-01).</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task WhenTheFreeDayIsLaterThanTheCurrentStart_TheFreeDayIsNamed()
    {
        const string person = "s157ao_p1", current = "s157ao_a1", closed = "s157ao_b1", next = "s157ao_c1";
        await _f.SeedPeopleAsync(person, current, closed, next);
        var admin = _f.Admin("s157ao_admin1");
        await ReportingLineAuditFixture.ExpectAsync(System.Net.HttpStatusCode.Created,
            await ApproverLineFixture.AssignAsync(
                admin, person, current, "2026-02-01", ReportingLineAuditFixture.FirstAssignment));
        await _f.ScalarAsync(
            """
            ALTER TABLE reporting_lines DROP CONSTRAINT IF EXISTS reporting_lines_no_overlap;
            INSERT INTO reporting_lines (employee_id, manager_id, organisation_id, relationship,
                                         effective_from, effective_to, created_by)
            VALUES ('s157ao_p1', 's157ao_b1', 'STY02', 'PRIMARY', '2026-02-15', '2026-04-01', 'TEST')
            """);
        var before = await _f.StoredAsync(person);

        var response = await ApproverLineFixture.AssignAsync(
            admin, person, next, "2026-01-15", ReportingLineAuditFixture.IfMatch(1));

        await ReportingLineAuditFixture.ExpectAsync(System.Net.HttpStatusCode.Conflict, response);
        var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("reporting_line_starts_too_early", body.GetProperty("error").GetString());
        Assert.Equal("2026-04-01", body.GetProperty("earliestDate").GetString());
        Assert.Equal(before, await _f.StoredAsync(person));
    }
}
