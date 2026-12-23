using System.Net;

namespace StatsTid.Tests.Regression.ReportingLine;

/// <summary>
/// S154 / TASK-15406 (QUAL-315; REF C-2 with plan ruling 1) — a bulk import says who was moved.
///
/// <para>
/// <b>Plain language.</b> The import records only one summary ("3 lines"). The owner's ruling: it records what the
/// same changes would record one at a time (the closed line and the new one for a person who had a manager, the new
/// line for one who had none), beside the summary row. A person whose line does not change gets nothing.
/// </para>
///
/// <para>
/// <b>Red conditions</b>: RED today as "Expected: Tuple (5, 1) / Actual: Tuple (0, 0)" (line rows, summary rows).
/// After TASK-15406, mutations: M25 (rows for every imported row, also the unchanged person) turns the count to 7 or
/// 6 line rows; M22 on the import's queue call gives a summary count of 0.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class ReportingLineImportAuditTests : IClassFixture<ReportingLineAuditFixture>
{
    private readonly ReportingLineAuditFixture _f;

    public ReportingLineImportAuditTests(ReportingLineAuditFixture fixture) => _f = fixture;

    [Fact]
    [Trait("S154", "RED")]
    public async Task AnImport_RecordsEachMovedPersonAndTheSummary_AndNothingForTheUnchanged()
    {
        const string actor = "rli_actor", old = "rli_old", next = "rli_new",
            moved1 = "rli_moved1", moved2 = "rli_moved2", first = "rli_first", same = "rli_same";
        const string lineOrg = ReportingLineAuditFixture.LineOrg;
        await _f.SeedAsync(ReportingLineAuditFixture.ActorOrg, actor);
        await _f.SeedAsync(lineOrg, old, next, moved1, moved2, first, same);
        await _f.SeedLineAsync(moved1, old);
        await _f.SeedLineAsync(moved2, old);
        await _f.SeedLineAsync(same, next);

        await ReportingLineAuditFixture.ExpectAsync(HttpStatusCode.OK, await ReportingLineAuditFixture.SendAsync(
            _f.GlobalAdmin(actor), HttpMethod.Post, "/api/admin/reporting-lines/import", new
            {
                organisationId = lineOrg,
                rows = new[] { moved1, moved2, first, same }
                    .Select(e => new { employeeId = e, managerId = next, effectiveFrom = "2026-06-01" }),
            }));

        var rows = await ReportingLineAuditFixture.AuditPageAsync(_f.GlobalAdmin("rli_reader"), actor);
        var summary = rows.Where(r => r.EventType == "ReportingLineBulkImported").ToList();
        var lines = rows.Where(r => r.EventType != "ReportingLineBulkImported").ToList();
        Assert.Equal((5, 1), (lines.Count, summary.Count));

        var assigned = lines.Where(r => r.EventType == "ReportingLineAssigned").ToList();
        Assert.Equal(
            new[] { first, moved1, moved2 },
            assigned.Select(r => r.Detail("employeeId")).OrderBy(e => e, StringComparer.Ordinal));
        Assert.All(assigned, r => Assert.Equal(next, r.Detail("managerId")));

        var closed = lines.Where(r => r.EventType == "ReportingLineSuperseded").ToList();
        Assert.Equal(
            new[] { moved1, moved2 },
            closed.Select(r => r.Detail("employeeId")).OrderBy(e => e, StringComparer.Ordinal));
        Assert.All(closed, r =>
        {
            Assert.Equal(old, r.Detail("previousManagerId"));
            Assert.Equal(next, r.Detail("newManagerId"));
        });

        Assert.Equal(3, summary[0].Details.GetProperty("lineCount").GetInt32());
        ReportingLineAuditFixture.AssertAttribution(rows, actor);
    }
}
