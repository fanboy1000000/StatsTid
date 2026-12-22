using System.Text.RegularExpressions;

namespace StatsTid.Tests.Unit.ArchitectureConstraints;

/// <summary>
/// S152 / TASK-15210-T, AC-8: the backend has one clock-time parser, <c>Services/WorkClock.cs</c> (plan C3). A
/// source scan of <c>src/Backend</c> for the ways a clock string is taken apart (split on ':', or the
/// <c>TimeOnly</c> / <c>TimeSpan</c> parse methods), comment lines left out.
/// </summary>
[Trait("S152", "RED")]
public sealed class SingleClockParserTests
{
    private const string SharedParser = "src/Backend/StatsTid.Backend.Api/Services/WorkClock.cs";

    private static readonly Regex ClockParsing = new(
        @"\.Split\(\s*(':'|"":"")|\b(TimeOnly|TimeSpan)\.(Try)?Parse(Exact)?\b", RegexOptions.Compiled);

    /// <summary>
    /// <b>Red conditions</b> (today): the offender list holds <c>ApprovalEndpoints.cs</c>,
    /// <c>BalanceEndpoints.cs</c>, <c>ComplianceEndpoints.cs</c> and <c>QuotaUseDeriver.cs</c>.
    /// </summary>
    [Fact]
    public void OnlyWorkClock_ParsesClockTimes_InTheBackend()
    {
        var root = RepositoryRoot();
        var files = Directory.EnumerateFiles(Path.Combine(root, "src", "Backend"), "*.cs", SearchOption.AllDirectories)
            .Select(path => (Path: path, Relative: Path.GetRelativePath(root, path).Replace('\\', '/')))
            .Where(f => !f.Relative.Contains("/bin/") && !f.Relative.Contains("/obj/"))
            .ToList();
        Assert.Contains(files, f => f.Relative.EndsWith("/Endpoints/SkemaEndpoints.cs", StringComparison.Ordinal));

        var offenders = files
            .Where(f => f.Relative != SharedParser)
            .Where(f => File.ReadLines(f.Path).Any(line =>
                !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && ClockParsing.IsMatch(line)))
            .Select(f => f.Relative)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(offenders.Count == 0, "Clock times are parsed outside WorkClock in: " + string.Join(", ", offenders));
        Assert.True(File.Exists(Path.Combine(root, SharedParser)), $"{SharedParser} does not exist.");
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "StatsTid.sln")))
                return dir.FullName;
        throw new InvalidOperationException("StatsTid.sln not found above the test binaries.");
    }
}
