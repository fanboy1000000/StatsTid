using System.Globalization;
using System.Text.Json;
using StatsTid.Tools.DemoSeed.Generation;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tests.DemoSeed;

/// <summary>
/// S150 TASK-15045 (item 5.2) — the generator writes the same dates whatever the culture of the machine that runs it.
///
/// <para><b>Why it matters, in plain words.</b> The demo writes every date as text, <c>yyyy-MM-dd</c>. Text formatted with
/// the machine's culture uses that culture's calendar: under Thai (<c>th-TH</c>, the Buddhist calendar) the year 2026 is
/// 2569, so a demo world generated there would be dated 543 years ahead. The committed seed and every other DemoSeed pin
/// are produced under the invariant culture, so none of them can see it.</para>
///
/// <para><b>Oracle.</b> The literal reference date 2026-06-15, and the same world generated under the invariant culture.
/// The world is the committed seed's (full scale, seed 42, 2026-06-15), which holds a row for each date the generator
/// formats: a leaver's end date, birth and start dates, reporting edges, absences and vikars (checked below, so the
/// comparison cannot pass on a world that lacks one).</para>
///
/// <para><b>Kind: F.</b> <b>Red conditions:</b> any of the generator's date formats reading the current culture. On the
/// base of TASK-15045 the manifest's reference date under <c>th-TH</c> reads <c>2569-06-15</c>. If the runner has no
/// <c>th-TH</c> culture, <see cref="CultureInfo.GetCultureInfo(string)"/> throws and the fact fails; it is never
/// skipped.</para>
/// </summary>
public sealed class GeneratorCultureTests
{
    private static readonly DateOnly Ref = new(2026, 6, 15);

    private sealed record Output(string ReferenceDate, string Manifest, string Sql);

    private static Output Run(CultureInfo culture)
    {
        var previous = CultureInfo.CurrentCulture;
        var previousUi = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        try
        {
            var dataset = new DemoGenerator("full", 42, Ref).Generate();

            Assert.Contains(dataset.Users, u => u.EmploymentEndDate is not null);
            Assert.NotEmpty(dataset.Manifest.ReportingEdges);
            Assert.Contains(dataset.Manifest.Activity, a => a.Absences.Count > 0);
            Assert.NotEmpty(dataset.Manifest.Vikars);

            return new Output(
                dataset.Manifest.ReferenceDate,
                GoldenLegacyPinTests.Normalize(
                    JsonSerializer.Serialize(dataset.Manifest, DemoManifestJsonContext.Default.DemoManifest)),
                GoldenLegacyPinTests.Normalize(SqlEmitter.Emit(dataset)));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }

    [Fact]
    public void UnderTheThaiBuddhistCalendar_TheGeneratorWritesTheSameDates_ManifestAndSql()
    {
        // The premise: the culture exists here and its calendar really moves the year.
        var thai = CultureInfo.GetCultureInfo("th-TH");
        Assert.IsType<ThaiBuddhistCalendar>(thai.DateTimeFormat.Calendar);
        Assert.Equal("2569-06-15", Ref.ToString("yyyy-MM-dd", thai));

        var invariant = Run(CultureInfo.InvariantCulture);
        var underThai = Run(thai);

        Assert.Equal("2026-06-15", invariant.ReferenceDate);
        Assert.Equal("2026-06-15", underThai.ReferenceDate);
        Assert.Equal(invariant.Manifest, underThai.Manifest);
        Assert.Equal(invariant.Sql, underThai.Sql);
    }
}
