using System.Text.RegularExpressions;

namespace StatsTid.Tests.Regression.HrFollowUp;

/// <summary>
/// S153 / TASK-15316 (PLAN-s153 P-9, "the Backend's limits"; ADR-034 D4) — a source scan of
/// <c>src/Backend</c> and <c>src/Infrastructure</c>: payroll owns <c>payroll_deliveries</c> and
/// <c>payroll_corrections</c>. The Backend never writes the first, never names the second, and never
/// reads a message's text. No database; runs locally. Shape of
/// <see cref="PayrollExportRecordsWriteGuardTests"/>.
///
/// <para>
/// The text rule is on the whole file, comments included: a file that names
/// <c>payroll_deliveries</c> has no <c>SELECT *</c>, no <c>alias.*</c> and not the word
/// <c>body</c>.
/// </para>
/// </summary>
public sealed class PayrollDeliveriesReadGuardTests
{
    private const string Deliveries = "payroll_deliveries";
    private const string Corrections = "payroll_corrections";

    private static readonly Regex WriteVerb = new(
        @"\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM|MERGE\s+INTO|TRUNCATE(\s+TABLE)?)\s+(ONLY\s+)?(public\.)?" + Deliveries + @"\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex WholeRowOrBody = new(
        @"\bSELECT\s+(DISTINCT\s+)?\*|\b\w+\.\*|\bbody\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Red conditions: paste an <c>UPDATE payroll_deliveries</c> into either tree.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void Backend_NeverWrites_PayrollDeliveries() =>
        Assert.Empty(SourceFiles().Where(f => WriteVerb.IsMatch(f.Text)).Select(f => f.Path));

    /// <summary>Red conditions: name <c>payroll_corrections</c> in either tree.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void Backend_NeverNames_PayrollCorrections() =>
        Assert.Empty(SourceFiles()
            .Where(f => f.Text.Contains(Corrections, StringComparison.OrdinalIgnoreCase))
            .Select(f => f.Path));

    /// <summary>Red conditions: read <c>d.*</c> or the <c>body</c> column in the list's repository.
    /// The first assertion fails before TASK-15316 (no file names the table yet), so the second
    /// cannot pass on nothing.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void Files_ThatName_PayrollDeliveries_ReadNoWholeRowAndNoBody()
    {
        var naming = SourceFiles()
            .Where(f => f.Text.Contains(Deliveries, StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.True(naming.Count > 0, $"No file under src/Backend or src/Infrastructure names {Deliveries}.");
        Assert.Empty(naming
            .SelectMany(f => WholeRowOrBody.Matches(f.Text).Select(m => $"{f.Path}: {m.Value}")));
    }

    private static IEnumerable<(string Path, string Text)> SourceFiles()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "StatsTid.sln")))
            dir = dir.Parent;
        var root = dir?.FullName
            ?? throw new InvalidOperationException("StatsTid.sln not found above " + AppContext.BaseDirectory);

        var separator = Path.DirectorySeparatorChar;
        foreach (var tree in new[] { "Backend", "Infrastructure" })
        {
            // A missing tree throws: the scan never passes by looking nowhere.
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", tree), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{separator}obj{separator}") || file.Contains($"{separator}bin{separator}"))
                    continue;
                yield return (Path.GetRelativePath(root, file), File.ReadAllText(file));
            }
        }
    }
}
