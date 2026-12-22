using System.Text.RegularExpressions;

namespace StatsTid.Tests.Unit.ArchitectureConstraints;

/// <summary>
/// S152 / TASK-15212-T (AC-42; QUAL-309) — nothing in <c>src</c> passes the status <c>SUBMITTED</c> to a
/// status update.
///
/// <para><b>Plain language.</b> A <c>SUBMITTED</c> month may still be saved into (S127 R6), yet it can be
/// approved. So a route that put a month into that state would let its hours change under the approver
/// without any version change. Old rows may carry it; no code may write it again.</para>
///
/// <para>A source scan with three checks: no argument of a status-update call is the literal; the approval
/// repository's conditional update is always given a literal (a variable could smuggle the value past the
/// first check); and raw SQL assigns it only in the repository's own status table.</para>
///
/// <para><b>Red conditions (mutation).</b> Pass <c>"SUBMITTED"</c> in one call (for example the send
/// command's status change): the first check lists that call.</para>
/// </summary>
[Trait("S152", "GUARD")]
public class ApprovalStatusSubmittedGuardTests
{
    private const string Repository = "ApprovalPeriodRepository.cs";

    // Comments are dropped and string literals swapped for numbered marks, so that brackets and commas
    // inside them cannot break the argument split.
    private static readonly Regex Lexeme = new(
        "(?<str>\\$*\"\"\"[\\s\\S]*?\"\"\"|(?:\\$@|@\\$|@)\"(?:[^\"]|\"\")*\"|\\$?\"(?:\\\\.|[^\"\\\\\\r\\n])*\")" +
        "|(?<chr>'(?:\\\\.|[^'\\\\\\r\\n])+')|(?<com>//[^\\r\\n]*|/\\*[\\s\\S]*?\\*/)",
        RegexOptions.Compiled);

    private static readonly Regex StatusUpdateCall = new(
        @"\b(?<name>TryUpdateStatusConditionalAsync|UpdateStatusAsync|BuildUpdateStatusCommand)\s*\(", RegexOptions.Compiled);

    private static readonly Regex AssignsSubmitted = new(@"\bSET\b[\s\S]*?\bstatus\s*=\s*'SUBMITTED'|^""status\s*=\s*'SUBMITTED'",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    [Fact]
    public void NoStatusUpdate_IsGivenSubmitted()
    {
        var passed = new List<string>();
        var conditionalStatuses = new List<string>();
        var sqlAssignments = new List<string>();

        foreach (var file in SourceFiles())
        {
            var strings = new List<string>();
            var code = Lexeme.Replace(File.ReadAllText(file), m =>
            {
                if (m.Groups["com"].Success)
                    return " ";
                if (m.Groups["chr"].Success)
                    return "'c'";
                strings.Add(m.Value);
                return $"§{strings.Count - 1}§";
            });
            var name = Path.GetFileName(file);

            sqlAssignments.AddRange(strings.Where(s => AssignsSubmitted.IsMatch(s)).Select(_ => name));

            foreach (Match call in StatusUpdateCall.Matches(code))
            {
                var arguments = Arguments(code, call.Index + call.Length);
                if (arguments.Count > 0 && arguments[0].StartsWith("NpgsqlConnection ", StringComparison.Ordinal))
                    continue; // a declaration, not a call

                var literals = arguments
                    .Select(a => Regex.Replace(a, @"^\w+\s*:\s*", ""))
                    .Select(a => Regex.Match(a, @"^§(\d+)§$"))
                    .Where(m => m.Success)
                    .Select(m => strings[int.Parse(m.Groups[1].Value)].Trim('"'))
                    .ToList();
                if (literals.Contains("SUBMITTED"))
                    passed.Add($"{name}: {call.Groups["name"].Value}");

                if (call.Groups["name"].Value == "TryUpdateStatusConditionalAsync")
                {
                    // (conn, tx, periodId, status, allowedSourceStates, ...)
                    var status = Regex.Match(arguments.Count > 3 ? arguments[3] : "", @"^(?:status\s*:\s*)?§(\d+)§$");
                    conditionalStatuses.Add(status.Success
                        ? strings[int.Parse(status.Groups[1].Value)].Trim('"')
                        : $"{name}: not a literal");
                }
            }
        }

        Assert.Empty(passed);

        // Non-vacuity: the four status changes of a month were really found, each with a literal.
        Assert.Equal(
            new[] { "APPROVED", "DRAFT", "EMPLOYEE_APPROVED", "REJECTED" },
            conditionalStatuses.Distinct().Order(StringComparer.Ordinal).ToArray());

        Assert.Equal(new[] { Repository }, sqlAssignments.ToArray());
    }

    /// <summary>The top-level arguments of the call whose opening bracket ends at <paramref name="from"/>.</summary>
    private static List<string> Arguments(string code, int from)
    {
        var arguments = new List<string>();
        var depth = 0;
        var start = from;
        for (var i = from; i < code.Length; i++)
        {
            var c = code[i];
            if (c is '(' or '[' or '{')
                depth++;
            else if (c is ')' or ']' or '}')
            {
                if (depth-- == 0)
                {
                    arguments.Add(code[start..i].Trim());
                    break;
                }
            }
            else if (c == ',' && depth == 0)
            {
                arguments.Add(code[start..i].Trim());
                start = i + 1;
            }
        }
        return arguments;
    }

    private static IEnumerable<string> SourceFiles()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && dir.GetFiles("*.sln").Length == 0)
            dir = dir.Parent;
        Assert.True(dir is not null, "repository root (*.sln) not found");

        var sep = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(Path.Combine(dir.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"));
    }
}
