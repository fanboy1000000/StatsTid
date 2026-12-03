using System.Globalization;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// S150 / TASK-15040-T (REF:187, item 6 of the brief) — the default stretches text the shared seeds write is exactly the
/// documented format for a person on the flex scheme all month: one run from the month's first day to the next month's
/// first day, <c>ON</c>.
///
/// <para><b>Plain language.</b> Every seeded tracked month carries this text. The stale-month walk (TASK-15044) compares it
/// with today's membership history character by character, so a seed in another spelling (a different separator, a
/// last day instead of the next first day, a Buddhist-calendar year on a Thai-language machine) would be refused as
/// stale and a Docker fact would fail for a reason that has nothing to do with the fact.</para>
///
/// <para><b>Kind N</b> (names <c>FlexLedgerSeed.DefaultStretches</c>, which this task creates). Red: mutation 15040-T/L-4
/// (the formatting made culture-sensitive) turns the Thai-culture row red; a last day instead of the next first day turns
/// every row red. Local, no Docker.</para>
/// </summary>
public sealed class FlexLedgerSeedDefaultStretchesTests
{
    [Theory]
    [InlineData(2026, 6, 1, "2026-06-01..2026-07-01 ON")]    // the format's own example
    [InlineData(2026, 6, 17, "2026-06-01..2026-07-01 ON")]   // any day of the month names the same month
    [InlineData(2026, 12, 1, "2026-12-01..2027-01-01 ON")]   // the day after December's end is next year's first
    [InlineData(2028, 2, 1, "2028-02-01..2028-03-01 ON")]    // a leap February still ends on the 1st of March
    public void One_run_from_the_first_of_the_month_to_the_first_of_the_next_ON(int year, int month, int day, string expected) =>
        Assert.Equal(expected, FlexLedgerSeed.DefaultStretches(new DateOnly(year, month, day)));

    [Fact]
    public void The_text_does_not_depend_on_the_machines_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH"); // Buddhist calendar: 2026 would read 2569
            Assert.Equal("2026-06-01..2026-07-01 ON", FlexLedgerSeed.DefaultStretches(new DateOnly(2026, 6, 1)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
