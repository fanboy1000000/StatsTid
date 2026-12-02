using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StatsTid.Tools.DemoSeed.Generation;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tests.DemoSeed;

/// <summary>
/// The draw fingerprint (S150 P-3; AC-2.19). Proves the generator's random draws stay put: for each pinned world,
/// the manifest serialised with the tool's own serializer (LF endings) MINUS every activity's WorkTime and
/// Allocations and MINUS every absence's Date (type, hours and list order kept) hashes to a frozen SHA-256.
/// The config stage (local profiles, customs, HR facts) lives on <c>DemoDataset</c>, not on the manifest, so it is
/// outside the fingerprint by construction: an emitter change cannot move it.
///
/// Kind: R (regression pin on the generator as wave 1 left it).
/// Red conditions: a draw added, removed or reordered at or before the generator's last draw, or a change to any
/// kept manifest field (trees, edges, grants, profile edits, activity rows, vikars, messy cases, unit plans).
/// Frozen from this task's merge (Block G); never re-captured. A red here is a change in the draws, fixed in the
/// generator, never in this file.
///
/// The two worlds are PinnedWorlds.December2025 and PinnedWorlds.June2026 in
/// tests/StatsTid.Tests.Regression/PayPin/PinnedWorlds.cs (internal to that project, so stated as literals here).
/// </summary>
public class DrawFingerprintTests
{
    // Source: PinnedWorlds.December2025 (activity month December 2025) and PinnedWorlds.June2026 (June 2026).
    private const int December2025Seed = 47;
    private static readonly DateOnly December2025Ref = new(2026, 1, 15);
    private const int June2026Seed = 45;
    private static readonly DateOnly June2026Ref = new(2026, 7, 15);

    private const string December2025Sha256 = "574ff4e4d07eb5596d668e68053a7d0ffd05597dcc67d901fa849501393b1259";
    private const string June2026Sha256 = "a378f0d9609d01f1c2cc03bdf2b1f36741c4c77d36aa7920c411373c222f1df0";

    [Fact]
    public void December2025World_DrawFingerprint_IsFrozen()
        => AssertFingerprint("December2025", December2025Seed, December2025Ref, December2025Sha256);

    [Fact]
    public void June2026World_DrawFingerprint_IsFrozen()
        => AssertFingerprint("June2026", June2026Seed, June2026Ref, June2026Sha256);

    private static void AssertFingerprint(string world, int seed, DateOnly referenceDate, string expectedSha)
    {
        var manifest = new DemoGenerator("smoke", seed, referenceDate).Generate().Manifest;

        var activityCount = manifest.Activity.Count;
        var absenceCount = manifest.Activity.Sum(a => a.Absences.Count);
        Assert.True(activityCount > 0, $"{world}: the world has no activity rows");
        Assert.True(absenceCount > 0, $"{world}: the world has no absences");

        foreach (var activity in manifest.Activity)
        {
            activity.WorkTime = null;   // null => key omitted (WhenWritingNull)
            activity.Allocations = null;
            foreach (var absence in activity.Absences) absence.Date = "";
        }

        var text = GoldenLegacyPinTests.Normalize(
            JsonSerializer.Serialize(manifest, DemoManifestJsonContext.Default.DemoManifest));

        // Not vacuous: every activity row is in the text, no absence carries a date, none was dropped.
        using (var doc = JsonDocument.Parse(text))
        {
            var rows = doc.RootElement.GetProperty("activity");
            Assert.Equal(activityCount, rows.GetArrayLength());
            var absences = 0;
            foreach (var row in rows.EnumerateArray())
            {
                Assert.False(row.TryGetProperty("workTime", out _));
                Assert.False(row.TryGetProperty("allocations", out _));
                foreach (var a in row.GetProperty("absences").EnumerateArray())
                {
                    absences++;
                    Assert.Equal("", a.GetProperty("date").GetString());
                    Assert.True(a.TryGetProperty("absenceType", out _));
                }
            }
            Assert.Equal(absenceCount, absences);
        }

        var sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

        if (sha != expectedSha)
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "draw-fingerprint-capture");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, world + ".canonical.json"), text, new UTF8Encoding(false));
        }

        Assert.True(sha == expectedSha,
            $"{world}: draw fingerprint moved (a draw was added, removed or reordered, or a kept field changed). "
            + $"Expected {expectedSha}, got {sha}; canonical text ({text.Length} chars) written to {AppContext.BaseDirectory}draw-fingerprint-capture/.");
    }
}
