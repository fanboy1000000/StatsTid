using System.Globalization;
using System.Text;

namespace StatsTid.Tests.Regression.PayPin;

/// <summary>
/// S150 / TASK-15082 (PIN-1's independent oracle, P-4, AC-4.2) — each recorded golden equals the text derived by hand.
///
/// <para>
/// <b>Why this exists, in plain language.</b> PIN-1 records what the system prints for six demo payslips and compares
/// later runs with that record. A record only proves the system agrees with itself: if the system had a mistake on the
/// day it was recorded, the mistake would be frozen in. So the six payslips were worked out by hand first, from the
/// demo's inputs and the agreement rules, before CI printed them (TASK-15080's figures), and typed out as the exact
/// text PIN-1 must print (<c>PayPin/HandDerived/</c>, one file per employee-month). This fact compares each golden with
/// that text. It reads files only: it never runs payroll, never calls the canonicaliser and never
/// reads product code, so the two sides stay independent.
/// </para>
///
/// <para>
/// <b>Three kinds of cell, three strengths of proof.</b> The hours, the closing, the norm, the cap state and the
/// stretches come from TASK-15080's figures (checked independently). The record's exit and breach columns follow from
/// those inputs by the column rules of <c>payroll_export_records</c>. The header's <c>lines:</c> counts are TASK-15080
/// figures too: the sum of the cycle-2 table's per-person lines (26+26+26 = 78; 28+28+27 = 83). Each line's wage type,
/// rule id, amount and period and the header's other counts are identifier cells, derived by hand from the documented
/// wage-type table, the seed and the three approved months: for those cells this fact is a frozen pin that detects
/// change; it does not verify them independently (W4-2).
/// </para>
///
/// <para>
/// <b>Order of checks.</b> The hand side first (exactly six files; each world's <c>lines:</c> count; the custom's
/// credit), then the golden: absent fails "awaiting capture (O-14)" and never skips; present is compared in full.
/// </para>
///
/// <para>
/// <b>Kind: R</b> (AC-4.2). Not Docker; no <c>Skip</c>, ever. <b>Red conditions:</b> (1) the golden is absent: the
/// message begins <c>awaiting capture (O-14)</c> (observed on the TASK-15082 branch, CI-W4's expected red); (2) the golden
/// differs from the hand text in any byte: a probe golden equal to the assembled hand text is green and the same text
/// with one closing changed is red, naming that line (<c>15082/L-p1</c>, <c>15082/L-p2</c>, detached worktree, never
/// committed); (3) a hand file's arithmetic is off: the custom's-credit identity fails naming the file.
/// </para>
/// </summary>
public sealed class PinOracleTests
{
    /// <summary>TASK-15080's custom credit (O-13): 24 December 2025 and 5 June 2026, a whole paid day given to everyone, with nothing worked that day.</summary>
    private const decimal CustomCredit = 7.40m;

    private const string HandDir = "tests/StatsTid.Tests.Regression/PayPin/HandDerived";
    private const string GoldenDir = "tests/StatsTid.Tests.Regression/PayPin/Golden";

    private static readonly string[] AllHandFiles =
    {
        "demo_styx1_0001_2025-12.txt", "demo_styx1_0003_2025-12.txt", "demo_styx1_0016_2025-12.txt",
        "demo_styx1_0018_2026-06.txt", "demo_styx1_0023_2026-06.txt", "demo_styx1_0028_2026-06.txt",
    };

    /// <summary>The world's six header lines (written by hand), and its three hand files in ordinal employee order.</summary>
    private static (string[] Header, string[] Files) World(string goldenFile) => goldenFile switch
    {
        "demo-2026-01-15.golden.txt" => (new[]
        {
            "pay-pin-golden v2",
            "world: scale=smoke referenceDate=2026-01-15 activityMonth=2025-12 seed=47",
            "manifestApprovedMonths: 3",
            "loaderPeriodsApproved: 3",
            "monthsCalculated: 3",
            "lines: 78",
        }, AllHandFiles[..3]),
        "demo-2026-07-15.golden.txt" => (new[]
        {
            "pay-pin-golden v2",
            "world: scale=smoke referenceDate=2026-07-15 activityMonth=2026-06 seed=45",
            "manifestApprovedMonths: 3",
            "loaderPeriodsApproved: 3",
            "monthsCalculated: 3",
            "lines: 83",
        }, AllHandFiles[3..]),
        _ => throw new ArgumentOutOfRangeException(nameof(goldenFile), goldenFile, "not a pinned world's golden"),
    };

    [Theory]
    [InlineData("demo-2026-01-15.golden.txt")]
    [InlineData("demo-2026-07-15.golden.txt")]
    public void GoldenEqualsHandDerivation(string goldenFile)
    {
        var root = LocateRepoRoot();
        var (header, files) = World(goldenFile);

        // --- The hand side -------------------------------------------------------------------------------------
        var handPath = Path.Combine(root, HandDir.Replace('/', Path.DirectorySeparatorChar));
        var present = new DirectoryInfo(handPath).GetFiles().Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(AllHandFiles.OrderBy(n => n, StringComparer.Ordinal).ToArray(), present);

        var hand = files.ToDictionary(f => f, f => ReadHandFile(Path.Combine(handPath, f), f));

        var lineRows = hand.Values.Sum(h => h.Lines.Length);
        Assert.Equal($"lines: {lineRows.ToString(CultureInfo.InvariantCulture)}", header[^1]);

        foreach (var f in files)
            AssertCustomCreditIdentity(f, hand[f]);

        // --- The golden ------------------------------------------------------------------------------------------
        var goldenPath = Path.Combine(root, GoldenDir.Replace('/', Path.DirectorySeparatorChar), goldenFile);
        if (!File.Exists(goldenPath))
        {
            Assert.Fail(
                $"awaiting capture (O-14): {GoldenDir}/{goldenFile} is absent. CI-W4's PIN-1 run prints the capture; the " +
                "Orchestrator compares it with the hand texts in a detached worktree and only then commits it, unchanged, as " +
                "this file. The hand side above is consistent.");
        }

        // Expected = the six header lines, then each file's record line, then each file's line rows, in file order.
        var expected = new List<(string Text, string Source)>();
        expected.AddRange(header.Select(h => (h, "header")));
        expected.AddRange(files.Select(f => (hand[f].Record, f)));
        foreach (var f in files)
            expected.AddRange(hand[f].Lines.Select(l => (l, f)));

        // The owner's checkout converts line endings; the canonical text is LF.
        var golden = ReadStrictUtf8(File.ReadAllBytes(goldenPath), goldenFile);
        var expectedText = string.Concat(expected.Select(e => e.Text + "\n"));
        if (string.Equals(expectedText, golden, StringComparison.Ordinal))
            return;

        var goldenLines = golden.Split('\n');
        var i = 0;
        while (i < expected.Count && i < goldenLines.Length && expected[i].Text == goldenLines[i])
            i++;
        var handLine = i < expected.Count ? expected[i].Text : "<end of hand text>";
        var source = i < expected.Count ? expected[i].Source : "-";
        var goldenLine = i < goldenLines.Length ? goldenLines[i] : "<end of golden>";
        Assert.Fail(
            $"{goldenFile} differs from the hand derivation, first at line {i + 1} (hand file: {source}).\n" +
            $"hand:   {handLine}\n" +
            $"golden: {goldenLine}");
    }

    /// <summary>
    /// Decodes a file for comparison, byte-faithfully: no byte-order mark (UTF-8, UTF-16 or UTF-32), valid UTF-8 and no NUL
    /// (a BOM-less UTF-16 file would otherwise decode as UTF-8 with NULs). The only normalisation is CRLF to LF.
    /// </summary>
    internal static string ReadStrictUtf8(byte[] bytes, string name)
    {
        bool Starts(params byte[] bom) => bytes.Length >= bom.Length && bytes.AsSpan(0, bom.Length).SequenceEqual(bom);
        if (Starts(0xEF, 0xBB, 0xBF) || Starts(0xFF, 0xFE) || Starts(0xFE, 0xFF))
            throw new InvalidDataException($"{name}: starts with a byte-order mark; the text must be BOM-less UTF-8.");
        string text;
        try
        {
            text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException($"{name}: not valid UTF-8.");
        }
        if (text.Contains('\0'))
            throw new InvalidDataException($"{name}: holds NUL characters (not UTF-8 text).");
        return text.Replace("\r\n", "\n");
    }

    /// <summary>
    /// The comparison reads bytes strictly: a byte-order mark or a non-UTF-8 encoding is refused, never silently consumed.
    ///
    /// <para><b>Kind: N</b> (names the strict reader this task creates). <b>Red conditions:</b> a reader that consumes a
    /// BOM (the old <c>File.ReadAllText</c> behaviour) accepts the BOM-prefixed rows and the first three assertions fail.</para>
    /// </summary>
    [Fact]
    public void ByteStrictReader_RefusesBomAndNonUtf8_AndOnlyNormalisesCrlf()
    {
        var plain = new UTF8Encoding(false).GetBytes("a\r\nb\n");
        Assert.Equal("a\nb\n", ReadStrictUtf8(plain, "plain"));

        Assert.Throws<InvalidDataException>(() => ReadStrictUtf8(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(plain).ToArray(), "utf8-bom"));
        Assert.Throws<InvalidDataException>(() => ReadStrictUtf8(new UnicodeEncoding(false, true).GetPreamble().Concat(new UnicodeEncoding(false, false).GetBytes("a\n")).ToArray(), "utf16-bom"));
        Assert.Throws<InvalidDataException>(() => ReadStrictUtf8(new UnicodeEncoding(false, false).GetBytes("a\n"), "utf16-no-bom"));
        Assert.Throws<InvalidDataException>(() => ReadStrictUtf8(new byte[] { 0x61, 0xFF, 0x0A }, "invalid-utf8"));
    }

    private sealed record HandFile(string Record, string[] Lines);

    /// <summary>A hand file: LF line endings, a final LF, one <c>record|</c> line, then <c>line|</c> rows.</summary>
    private static HandFile ReadHandFile(string path, string name)
    {
        var text = ReadStrictUtf8(File.ReadAllBytes(path), name);
        Assert.True(text.EndsWith('\n') && !text.EndsWith("\n\n", StringComparison.Ordinal), $"{name}: must end with exactly one LF");
        var rows = text[..^1].Split('\n');
        Assert.StartsWith("record|", rows[0], StringComparison.Ordinal);
        Assert.All(rows.Skip(1), r => Assert.StartsWith("line|", r, StringComparison.Ordinal));
        return new HandFile(rows[0], rows.Skip(1).ToArray());
    }

    /// <summary>
    /// The custom's credit as a named check (W4-1): opening + worked + credited absence + custom credit − result_norm =
    /// closing, with nothing removed by the cap and no exit. Reads the hand file only: once a golden equals the hand
    /// text, it proves the system's custom credit is <see cref="CustomCredit"/>.
    /// </summary>
    private static void AssertCustomCreditIdentity(string name, HandFile file)
    {
        var fields = file.Record.Split('|')
            .Skip(3)
            .Select(f => f.Split('=', 2))
            .ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);

        Assert.Equal("0", fields["flex_cap_removed_hours"]);
        foreach (var exit in new[] { "flex_exit_kind", "flex_exit_date", "flex_exit_forfeited_hours", "flex_exit_deficit_hours" })
            Assert.Equal("~", fields[exit]);

        decimal Number(string s) => decimal.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        decimal Hours(string ruleId) => file.Lines
            .Select(l => l.Split('|'))
            .Where(c => c[5] == ruleId)
            .Sum(c => Number(c[7]));

        var closing = Number(fields["opening"]) + Hours("NORM_CHECK_37H") + Hours("ABSENCE_CALC") + CustomCredit
                      - Number(fields["result_norm"]);
        Assert.True(
            closing == Number(fields["closing"]),
            $"{name}: opening + worked + absence + custom credit {CustomCredit} - norm = {closing}, but the record says closing={fields["closing"]}");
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
            "Could not locate the repository root (a directory containing *.sln) from the test bin "
            + $"output. Searched upward from: {AppContext.BaseDirectory}");
    }
}
