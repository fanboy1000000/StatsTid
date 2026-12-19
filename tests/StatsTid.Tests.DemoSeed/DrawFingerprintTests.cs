using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StatsTid.Tools.DemoSeed.Generation;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tests.DemoSeed;

/// <summary>
/// The draw fingerprint (S150 P-3; AC-2.19). Proves the generator's random draws stay put: for each pinned world,
/// the manifest serialised with the tool's own serializer (LF endings, invariant culture) MINUS every activity's
/// WorkTime and Allocations and MINUS every absence's Date (type, hours and list order kept), followed by one
/// labelled further draw read from the generator's own <c>_rng</c> after <c>Generate()</c>, hashes to a frozen
/// SHA-256. Everything after the picking stages (unit pass, work fill, config stage) draws nothing from <c>_rng</c>,
/// so the tail value moves only if a draw is added or removed.
/// The config stage (local profiles, customs, HR facts) lives on <c>DemoDataset</c>, not on the manifest, so it is
/// outside the fingerprint by construction: an emitter change cannot move it.
///
/// Kind: R (regression pin on the generator as wave 1 left it).
/// Red conditions: a draw added or removed anywhere in the <c>_rng</c> stream (through the kept fields or the tail
/// value), or a change to any kept manifest field (trees, edges, grants, profile edits, activity rows, vikars,
/// messy cases, unit plans).
/// NOT caught here: a reorder of draws, or a value-only change of a drawn value the manifest does not keep (names,
/// employment category, birth and start dates, a leaver's end date). CommittedDemoSeedTests and PIN-1 hold those.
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

    private const string December2025Sha256 = "f4047f2e6ad70c699660f4de5dccb474b801bfbbc382d05c986503132c2fe4ea";
    private const string June2026Sha256 = "d7b0ae859c269e18959b3762de9fc44d72ba0dd5c9db2a3c92041929abdeca54";

    [Fact]
    public void December2025World_DrawFingerprint_IsFrozen()
        => AssertFingerprint("December2025", December2025Seed, December2025Ref, December2025Sha256);

    [Fact]
    public void June2026World_DrawFingerprint_IsFrozen()
        => AssertFingerprint("June2026", June2026Seed, June2026Ref, June2026Sha256);

    private static void AssertFingerprint(string world, int seed, DateOnly referenceDate, string expectedSha)
    {
        // Culture-proof: the generator formats its dates in the invariant culture (S150 TASK-15045, GeneratorCultureTests); the run is pinned to it too, so no formatting elsewhere can make the literals depend on the machine.
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        try { AssertFingerprintCore(world, seed, referenceDate, expectedSha); }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    private static void AssertFingerprintCore(string world, int seed, DateOnly referenceDate, string expectedSha)
    {
        var generator = new DemoGenerator("smoke", seed, referenceDate);
        var manifest = generator.Generate().Manifest;

        var rngField = typeof(DemoGenerator).GetField("_rng", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.True(rngField?.GetValue(generator) is Random,
            "the generator's _rng field was not found; the draw fingerprint needs it");
#pragma warning disable CA5394 // the demo generator's seeded Random is the thing under test, not a security source
        var tail = ((Random)rngField!.GetValue(generator)!).Next();
#pragma warning restore CA5394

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

        var json = GoldenLegacyPinTests.Normalize(
            JsonSerializer.Serialize(manifest, DemoManifestJsonContext.Default.DemoManifest));
        var text = json + "\n#rng-tail:" + tail.ToString(CultureInfo.InvariantCulture) + "\n";

        // Not vacuous: every activity row is in the text, no absence carries a date, none was dropped.
        using (var doc = JsonDocument.Parse(json))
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
            $"{world}: draw fingerprint moved (a draw was added or removed, or a kept field changed). "
            + $"Expected {expectedSha}, got {sha}; canonical text ({text.Length} chars) written to {AppContext.BaseDirectory}draw-fingerprint-capture/.");
    }
}
