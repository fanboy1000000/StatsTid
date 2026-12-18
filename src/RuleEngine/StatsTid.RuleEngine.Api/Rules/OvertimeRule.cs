namespace StatsTid.RuleEngine.Api.Rules;

/// <summary>
/// <c>OVERTIME_CALC</c>: the overtime row of the timeline answer, which has no lines for any agreement
/// since <c>monthly-norm-v1</c> (ADR-043 D2, stage 1; <see cref="MonthlyTimelineCore"/> builds it).
///
/// <para>
/// <b>Why.</b> Overtime (HK, PROSA) and merarbejde (AC) are due only for hours a leader ordered or
/// accepted afterwards as necessary (ADR-043 D3, V3), and StatsTid records no such decision until
/// stage 2. Until then every hour above the month's norm is a flex hour, hour for hour, for everyone
/// (D2). The weekly rule this class held, +50 % from 37 h and +100 % from 40 h a week for HK and PROSA
/// and merarbejde at 1:1 for AC, rested on no source and counted the same hours in flex as well
/// (ADR-043 "What is wrong today", items 1–4); it is retired. Stage 2 pays a decided hour a flat +50 %
/// (D4). The row id stays, because payroll accepts a timeline answer only with its three rows.
/// </para>
/// </summary>
public static class OvertimeRule
{
    public const string RuleId = "OVERTIME_CALC";
}
