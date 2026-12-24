namespace StatsTid.SharedKernel.Calendar;

/// <summary>
/// What <see cref="DayFlex.ForDay"/> hands back: <see cref="Counted"/> is the hours worked that count toward
/// flex, <see cref="Difference"/> how far the day moves flex, signed.
/// </summary>
public readonly record struct DayFlexResult(decimal Counted, decimal Difference);

/// <summary>
/// The one sum for what a single day does to flex (ADR-043 D2, D6; ADR-002's amendment on shared rule
/// arithmetic).
///
/// <para>
/// <b>Why.</b> An hour above the norm that no leader ordered is a flex hour, carried hour for hour
/// (PAV 19.5.6). An institution may cap how many worked hours one day can count: its own local setting,
/// since there is no central flex agreement (PAV 19.5.1). Payroll's settlement and any screen that shows a
/// day's difference must do this sum alike, so it lives here once.
/// </para>
///
/// <para>
/// <b>The rule.</b> counted = min(worked, cap), or worked with no cap; difference = counted + credits −
/// (norm − reduction). The cap limits worked hours only, never credits. Example: norm 7.40, cap 9.00,
/// 10.50 h worked: 9.00 counts and the day gives +1.60.
/// </para>
///
/// <para>
/// <b>Left to the caller:</b> which days are on the flex scheme, and rounding. Nothing is rounded here,
/// because payroll settles on unrounded hours. The inputs arrive already resolved for the day's agreement
/// and OK version.
/// </para>
///
/// <para>Pure (ADR-002): no I/O, no clock, no ambient state.</para>
/// </summary>
public static class DayFlex
{
    /// <summary>
    /// One day's counted hours and difference. <paramref name="credits"/> is the hours paid absence and a
    /// customary day are credited, <paramref name="reduction"/> the hours unpaid leave takes off
    /// <paramref name="norm"/>, and <paramref name="dailyCap"/> the daily credit cap in force that day
    /// (null: none).
    /// </summary>
    public static DayFlexResult ForDay(
        decimal worked, decimal credits, decimal norm, decimal reduction, decimal? dailyCap)
    {
        var counted = dailyCap is { } cap && worked > cap ? cap : worked;
        return new DayFlexResult(counted, counted + credits - (norm - reduction));
    }
}
