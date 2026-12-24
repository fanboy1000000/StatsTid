using System.Text.RegularExpressions;

namespace StatsTid.Tests.Unit.ArchitectureConstraints;

/// <summary>
/// Single-source guard for the vacation-accrual formula (ADR-030; the rates of S156, QUAL-308).
///
/// <para>
/// The formula lives in the dependency-free SharedKernel leaf
/// <c>StatsTid.SharedKernel.Calendar.AccrualMath</c>, because the Backend may not reference the
/// RuleEngine assembly (PAT-005). The fingerprints are its rates: <c>2.08m</c> (a whole vacation month),
/// <c>0.07m</c> (a day of a part month) and <c>0.42m</c> (a month of the other types). No other executable
/// line under <c>src</c> may hold one of them, and AccrualMath must hold all three: a pasted copy turns
/// the guard red, and so does an AccrualMath without them. Comment lines are stripped before matching.
/// </para>
/// </summary>
public class AccrualMathSingleSourceTests
{
    /// <summary>The single file (repo-relative, forward-slash) that may host the formula body.</summary>
    private const string CanonicalRelativePath =
        "src/SharedKernel/StatsTid.SharedKernel/Calendar/AccrualMath.cs";

    private static Regex Rate(string literal) =>
        new(@"(?<![\d.])" + Regex.Escape(literal) + @"[mM]\b", RegexOptions.Compiled);

    private static readonly Regex MonthIndexCallPattern =
        new(@"\bMonthIndex\s*\(", RegexOptions.Compiled);

    /// <summary>
    /// Each rate appears in executable text in exactly one file, AccrualMath. Red conditions: today no
    /// file holds a rate ("Found 0 occurrence(s)"). GUARD half once green: M8 (a copy of the formula in
    /// BalanceEndpoints.cs) makes two hits.
    /// </summary>
    [Theory]
    [Trait("S156", "RED")]
    [InlineData("2.08")]
    [InlineData("0.07")]
    [InlineData("0.42")]
    public void EachRate_LivesOnlyInAccrualMath(string literal)
    {
        var hits = ScanSrcForExecutablePattern(Rate(literal));

        Assert.True(
            hits.Count == 1 && AreEqualPath(hits[0], CanonicalRelativePath),
            BuildFailureMessage($"the accrual rate {literal}m", hits));
    }

    /// <summary>
    /// The month-ordinal helper of the old formula has no copy outside AccrualMath. GUARD: passes today.
    /// Mutation: a second <c>MonthIndex(</c> in any other file under <c>src</c>.
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public void ExecutableMonthIndex_LivesNowhereElse()
    {
        var hits = ScanSrcForExecutablePattern(MonthIndexCallPattern);

        Assert.True(
            hits.All(h => AreEqualPath(h, CanonicalRelativePath)),
            BuildFailureMessage("an executable MonthIndex(...)", hits));
    }

    /// <summary>
    /// The two Backend endpoints only DELEGATE: none of the rates in their executable text. GUARD: passes
    /// today. Mutation: M8, a copy of the formula pasted into BalanceEndpoints.cs.
    /// </summary>
    [Theory]
    [Trait("S156", "GUARD")]
    [InlineData("src/Backend/StatsTid.Backend.Api/Endpoints/BalanceEndpoints.cs")]
    [InlineData("src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs")]
    public void FormerMirrorSites_OnlyDelegate_NoFormulaBody(string relativePath)
    {
        var repoRoot = LocateRepoRoot();
        var absolute = Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(absolute),
            $"Expected former-mirror file '{relativePath}' to exist; if it moved, update this guard.");

        var executableText = StripComments(File.ReadAllText(absolute));

        foreach (var literal in new[] { "2.08", "0.07", "0.42" })
        {
            Assert.False(Rate(literal).IsMatch(executableText),
                $"'{relativePath}' contains the accrual rate {literal}m. This file must DELEGATE to " +
                "StatsTid.SharedKernel.Calendar.AccrualMath.EarnedToDate, not re-declare the formula.");
        }
    }

    // ── helpers ──

    /// <summary>
    /// Enumerates <c>src/**/*.cs</c> (skipping <c>obj</c>/<c>bin</c>), strips comment lines, and
    /// returns the repo-relative (forward-slash) paths whose EXECUTABLE text matches
    /// <paramref name="pattern"/>.
    /// </summary>
    private static List<string> ScanSrcForExecutablePattern(Regex pattern)
    {
        var repoRoot = LocateRepoRoot();
        var srcDir = Path.Combine(repoRoot, "src");
        Assert.True(Directory.Exists(srcDir), $"src directory not found under repo root '{repoRoot}'.");

        var hits = new List<string>();
        foreach (var file in Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories))
        {
            if (IsGeneratedPath(file)) continue;

            var executableText = StripComments(File.ReadAllText(file));
            if (!pattern.IsMatch(executableText)) continue;

            hits.Add(Path.GetRelativePath(repoRoot, file).Replace('\\', '/'));
        }
        return hits;
    }

    /// <summary>True for build-output paths (obj/bin) that may shadow-copy source.</summary>
    private static bool IsGeneratedPath(string file) =>
        file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
        file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    /// <summary>
    /// Removes C# comments so the formula's prose DESCRIPTION (which appears in
    /// XML-doc <c>&lt;summary&gt;</c> blocks) is not scanned as executable code. Strips
    /// block comments (<c>/* … */</c>, including <c>/// </c>-free doc blocks) then any line whose
    /// first non-whitespace is <c>//</c> or <c>///</c>. Conservative: it does not attempt to parse
    /// string literals (the accrual fingerprints never appear inside a string literal in this
    /// codebase), keeping the stripper simple and deterministic.
    /// </summary>
    private static string StripComments(string source)
    {
        // 1) Block comments (covers /* */ and any /** */ doc blocks).
        var noBlocks = Regex.Replace(source, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        // 2) Whole-line // and /// comments (the form AccrualMath's formula doc uses).
        var kept = noBlocks
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal));

        return string.Join('\n', kept);
    }

    private static bool AreEqualPath(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string BuildFailureMessage(string what, IReadOnlyList<string> hits)
    {
        var found = hits.Count == 0
            ? "(no file matched: the formula is not there)"
            : string.Join(Environment.NewLine, hits.Select(h => $"  - {h}"));
        return
            $"Single-source invariant: {what} must exist in EXACTLY one file " +
            $"('{CanonicalRelativePath}'). Found {hits.Count} occurrence(s) under src/:{Environment.NewLine}{found}" +
            $"{Environment.NewLine}If a former mirror (Balance / Skema endpoints) re-declared the " +
            "formula, delete the local copy and delegate to AccrualMath.EarnedToDate. If a NEW legitimate home is " +
            "intended, that requires Orchestrator approval + a KB/ADR update, then update CanonicalRelativePath here.";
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
