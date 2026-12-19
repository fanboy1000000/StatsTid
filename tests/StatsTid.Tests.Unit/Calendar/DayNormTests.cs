using StatsTid.SharedKernel.Calendar;

namespace StatsTid.Tests.Unit.Calendar;

/// <summary>
/// S145 / TASK-14506 — pins for <c>StatsTid.SharedKernel.Calendar.DayNorm</c>, the ONE place that
/// turns "weekly hours × part-time fraction" into "this weekday's norm" (TASK-14505 contract,
/// R40; precision rule at refinement :548; ruling Q2 = A).
///
/// <para>
/// <b>Plain language.</b> The month norm, flex and the hours a day of absence is credited all need to know
/// what one working day is worth; no overtime code reads it.
/// The screen (<c>DailyNormCalculator</c>) and the payslip rules must agree on it to the hundredth
/// of an hour, otherwise an employee sees 30.00 h on the screen and is paid against 30.007 h. So
/// both now call one helper, and this file pins what that helper returns for a weekday:
/// <c>weekly × fraction ÷ 5</c> rounded to 2 decimals, half to even (the .NET default). The norm of a
/// given date, 0 on a weekend and on a weekday søgnehelligdag, is <c>MonthNorm.ForDay</c>'s and is
/// pinned in <c>MonthNormTests</c> (R-D99). The figures below are hand-derived from the spec, never
/// read back from the code.
/// </para>
///
/// <para>
/// <b>Why 0.811.</b> A 30-hour contract is stored as 30 ÷ 37 = 0.811 (NUMERIC(4,3),
/// <c>init.sql:559</c>). 37 × 0.811 ÷ 5 = 6.0014 → <b>6.00</b>; the same fraction on a 40-hour week
/// gives 40 × 0.811 ÷ 5 = 6.488 → <b>6.49</b>. A week of five such days is therefore 30.00 / 32.45, not
/// the 30.007 / 32.44 that a week-level multiplication produces.
/// </para>
///
/// <para>
/// <b>Red conditions</b> (RED by MUTATION, never by reverting — a compile error is not RED;
/// <c>docs/AGENTS.md</c> § "RED evidence"): MU-14 swaps the rounding to
/// <c>MidpointRounding.AwayFromZero</c> and trips <c>DayNorm_HalfToEven_AtMidpoint</c> on its first
/// four rows. The 0.811 fact has no named MU of its own: 6.0014 and 6.488 are not midpoints, so MU-14
/// leaves it green; it fails when <c>ForWeekday</c> stops rounding (Expected 6.00, Actual 6.0014,
/// observed). MU-15 (weekends given the weekday norm) has no subject in this file, because
/// <c>DayNorm</c> gives no amount for a date (R-D99); a weekend day and a weekday søgnehelligdag at 0
/// are pinned by <c>MonthNormTests.ForDay_HolidayAndWeekendAreZero_OrdinaryWeekdayIsTheDayNorm</c>.
/// </para>
/// </summary>
public sealed class DayNormTests
{
    [Fact]
    public void DayNorm_Fraction0811_At37And40WeeklyHours_Gives600And649() // S150 TASK-15072-T (R-D101): renamed from DayNorm_Fraction0811_Norm600_Threshold100_649; the name spelt a retired overtime threshold
    {
        // 37.0 × 0.811 / 5 = 6.0014 → 6.00 ; 40.0 × 0.811 / 5 = 6.488 → 6.49 (refinement :548).
        Assert.Equal(6.00m, DayNorm.ForWeekday(37.0m, 0.811m));
        Assert.Equal(6.49m, DayNorm.ForWeekday(40.0m, 0.811m));
    }

    [Fact]
    public void DayNorm_FullTimeAndHalfTime_ExactFigures()
    {
        // The exact (no rounding needed) anchors every other figure in the sprint is built on.
        Assert.Equal(7.40m, DayNorm.ForWeekday(37.0m, 1.0m));
        Assert.Equal(8.00m, DayNorm.ForWeekday(40.0m, 1.0m));
        Assert.Equal(3.70m, DayNorm.ForWeekday(37.0m, 0.5m));
        Assert.Equal(7.20m, DayNorm.ForWeekday(36.0m, 1.0m)); // the synthetic OK26 week of 36 h
    }

    public static TheoryData<decimal, decimal, decimal> MidpointRows => new()
    {
        // weekly, fraction, expected (2 decimals, half to even). weekly × fraction / 5 is an EXACT
        // x.xx5 in every row, so the only thing deciding the result is the midpoint rule.
        { 37.0m, 0.625m, 4.62m },  // 4.625 → even 4.62   (away-from-zero would give 4.63)
        { 37.0m, 0.125m, 0.92m },  // 0.925 → even 0.92   (away-from-zero would give 0.93)
        { 0.125m, 1.0m, 0.02m },   // 0.025 → even 0.02   (away-from-zero would give 0.03)
        { 0.225m, 1.0m, 0.04m },   // 0.045 → even 0.04   (away-from-zero would give 0.05)
        // Control row where "to even" and "away from zero" AGREE (7 is odd, so even rounds UP):
        // proves the helper is round-half-to-EVEN, not "round half down".
        { 0.375m, 1.0m, 0.08m },   // 0.075 → even 0.08
    };

    [Theory]
    [MemberData(nameof(MidpointRows))]
    public void DayNorm_HalfToEven_AtMidpoint(decimal weekly, decimal fraction, decimal expected)
    {
        Assert.Equal(expected, DayNorm.ForWeekday(weekly, fraction));
    }
}
