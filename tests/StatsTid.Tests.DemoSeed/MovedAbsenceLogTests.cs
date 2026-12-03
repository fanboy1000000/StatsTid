using System.Globalization;
using StatsTid.Tools.DemoSeed.Generation;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tests.DemoSeed;

/// <summary>
/// S150 TASK-15022-T — the generator's moved-absence log equals trace N-B's six moves, exactly (AC-2.19; r3.1
/// REF:179-180 and REF:316).
///
/// <para>The two pinned worlds are <c>PinnedWorlds.December2025</c> (seed 47, reference date 2026-01-15, so December
/// 2025) and <c>PinnedWorlds.June2026</c> (seed 45, 2026-07-15, June 2026) in
/// <c>tests/StatsTid.Tests.Regression/PayPin/PinnedWorlds.cs</c> (internal to that project, so literals here).
/// Expected values are trace N-B's list, copied from the spec: the log holds these six and nothing else. Dates:
/// December 2025 opens on Monday 1; Thursday 25 and Friday 26 are holidays, 27/28 the weekend, Monday 29 the first
/// free working day. In June 2026 Friday 5 is a whole paid custom, 6/7 the weekend, Monday 8 the next working day.</para>
///
/// <para>Kind: N (names <c>DemoGenerator.MovedAbsences</c>, which TASK-15022 creates). Red conditions: the pass moving
/// off holidays only (world 45 loses both moves: 15022-T/L-2), or a move missing, extra or to another day.</para>
/// </summary>
public sealed class MovedAbsenceLogTests
{
    private sealed record Move(string Employee, string Type, string Before, string After);

    // Trace N-B, seed 47 / December 2025.
    private static readonly Move[] World47 =
    {
        new("demo_styx1_0002", "VACATION", "2025-12-26", "2025-12-29"),
        new("demo_styx1_0004", "SICK_DAY", "2025-12-25", "2025-12-29"),
        new("demo_styx1_0016", "VACATION", "2025-12-26", "2025-12-29"),
        new("demo_styx1_0030", "CARE_DAY", "2025-12-25", "2025-12-29"),
    };

    // Trace N-B, seed 45 / June 2026.
    private static readonly Move[] World45 =
    {
        new("demo_styx1_0021", "SICK_DAY", "2026-06-05", "2026-06-08"),
        new("demo_styx1_0023", "VACATION", "2026-06-05", "2026-06-08"),
    };

    /// <summary>The generator formats its dates in the invariant culture (S150 TASK-15045); run under the invariant one anyway (as
    /// <c>DrawFingerprintTests</c> does) so the machine's culture cannot matter.</summary>
    private static (DemoDataset Dataset, IReadOnlyList<Move> Log) Run(int seed, DateOnly reference)
    {
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        try
        {
            var generator = new DemoGenerator("smoke", seed, reference);
            var dataset = generator.Generate();
            var log = generator.MovedAbsences
                .Select(m => new Move(m.EmployeeId, m.AbsenceType,
                    m.Before.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    m.After.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
                .OrderBy(m => m.Employee, StringComparer.Ordinal)
                .ToList();
            return (dataset, log);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    [Fact]
    public void Worlds47And45_EqualTraceNB()
    {
        Assert.Equal(World47, Run(47, new DateOnly(2026, 1, 15)).Log);
        Assert.Equal(World45, Run(45, new DateOnly(2026, 7, 15)).Log);
    }

    [Theory]
    [InlineData(47, 2026, 1)]
    [InlineData(45, 2026, 7)]
    public void TheManifestCarriesTheAfterDates_AndNoLongerTheBeforeDates(int seed, int refYear, int refMonth)
    {
        var (dataset, log) = Run(seed, new DateOnly(refYear, refMonth, 15));
        Assert.NotEmpty(log);

        foreach (var move in log)
        {
            var activity = dataset.Manifest.Activity.Single(a => a.EmployeeId == move.Employee);
            var ofType = activity.Absences.Where(a => a.AbsenceType == move.Type).Select(a => a.Date).ToList();
            Assert.Contains(move.After, ofType);
            Assert.DoesNotContain(move.Before, ofType);
        }
    }
}
