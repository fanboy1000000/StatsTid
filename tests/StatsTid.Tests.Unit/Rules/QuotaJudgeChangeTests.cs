using StatsTid.Backend.Api.Services;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15003-T (R-5a-8; N-1 (a); S145 R23/R4) — the change the quota gate judges, <see cref="QuotaUseDeriver.JudgeChange"/>.
///
/// <para><b>Plain language.</b> The overbooking check judges what the employee books in a save, less what they give back, and
/// nothing else. A booking is a row the save creates or raises; a clear, or a row lowered to fewer hours, is a give-back. A row
/// re-posted at the same hours is not a booking, even if its days moved because the day changed; neither is a row the save does
/// not post. So the same edit is judged alike whether or not the browser re-sends an unchanged cell. The save is only judged when
/// it books something (<c>Gated</c> above 0) and the judged change J is above 0 (<c>Fires</c>). Expected figures are worked
/// by hand from that rule; days are 4-decimal figures like the recorded ones.</para>
///
/// <para><b>Kind N</b> (the function is new). Task-local mutations: <c>15003-T/L-1</c> (a row re-posted at the same hours counts
/// as raised: <c>&gt;=</c> for <c>&gt;</c>) turns red the same-hours exclusions and Codex's re-posted shape; <c>15003-T/L-2</c>
/// (a clear is not a give-back) turns red the clear facts.</para>
/// </summary>
public class QuotaJudgeChangeTests
{
    // Rows: (posted hours, posted days, replaced hours, replaced days). Null hours: a clear, or no current row.
    private static SavedQuotaRow Created(decimal hours, decimal days) => new(hours, days, null, 0m);
    private static SavedQuotaRow Clear(decimal replacedHours, decimal replacedDays) => new(null, 0m, replacedHours, replacedDays);
    private static SavedQuotaRow Repost(decimal hours, decimal days, decimal replacedHours, decimal replacedDays) =>
        new(hours, days, replacedHours, replacedDays);

    /// <summary>
    /// Codex's case: a 3.5 h booking on a 7 h day (0.5) in a save that also re-posts the unchanged 3.7 h vacation whose days rose from
    /// 0.4714 to 0.5286 (same hours). J = 0.5, not 0.5 + 0.0572. The same without the re-post gives 0.5. Both Gated 0.5, both fire.
    /// </summary>
    [Fact]
    public void CodexCase_BookingAndUnchangedRepost_JudgesTheBookingOnly()
    {
        var withRepost = QuotaUseDeriver.JudgeChange([Created(3.5m, 0.5m), Repost(3.7m, 0.5286m, 3.7m, 0.4714m)]);
        var without = QuotaUseDeriver.JudgeChange([Created(3.5m, 0.5m)]);

        Assert.Multiple(
            () => Assert.Equal(new QuotaJudgement(0.5m, 0.5m), withRepost),
            () => Assert.Equal(new QuotaJudgement(0.5m, 0.5m), without),
            () => Assert.True(withRepost.Fires),
            () => Assert.True(without.Fires));
    }

    /// <summary>A raised row (more hours than the current row) counts its new days less the replaced days: 7.4 h (1.0) over 3.7 h (0.5) is +0.5.</summary>
    [Fact]
    public void RaisedRow_CountsItsChange()
    {
        var judgement = QuotaUseDeriver.JudgeChange([Repost(7.4m, 1.0m, 3.7m, 0.5m)]);

        Assert.Equal(new QuotaJudgement(0.5m, 0.5m), judgement);
    }

    /// <summary>A clear gives the stored days back: J = -1.0, Gated 0, so it never fires; a clear of nothing gives nothing.</summary>
    [Fact]
    public void Clear_IsAGiveBack_AndNeverFires_AndAClearOfNothingIsNothing()
    {
        var clear = QuotaUseDeriver.JudgeChange([Clear(7.4m, 1.0m)]);
        var nothing = QuotaUseDeriver.JudgeChange([new SavedQuotaRow(null, 0m, null, 0m)]);

        Assert.Multiple(
            () => Assert.Equal(new QuotaJudgement(0m, -1.0m), clear),
            () => Assert.False(clear.Fires),
            () => Assert.Equal(new QuotaJudgement(0m, 0m), nothing));
    }

    /// <summary>A row lowered to fewer hours whose days fell is a give-back: 3.7 h (0.5) over 7.4 h (1.0) is -0.5, Gated 0.</summary>
    [Fact]
    public void LoweredRow_WhoseDaysFell_IsAGiveBack()
    {
        var judgement = QuotaUseDeriver.JudgeChange([Repost(3.7m, 0.5m, 7.4m, 1.0m)]);

        Assert.Multiple(
            () => Assert.Equal(new QuotaJudgement(0m, -0.5m), judgement),
            () => Assert.False(judgement.Fires));
    }

    /// <summary>
    /// Give-backs make room in the same save: a booking of 1.0 with a clear of 0.4 is J = 0.6 and fires; a booking of 0.3 with a clear
    /// of 1.0 is J = -0.7 and does not fire although it books (Gated 0.3 above 0, J not above 0).
    /// </summary>
    [Fact]
    public void GiveBacksNetAgainstTheBooking_AndFiresOnlyWhenBothAreAboveZero()
    {
        var fires = QuotaUseDeriver.JudgeChange([Created(7.4m, 1.0m), Clear(3.0m, 0.4m)]);
        var doesNot = QuotaUseDeriver.JudgeChange([Created(2.2m, 0.3m), Clear(7.4m, 1.0m)]);

        Assert.Multiple(
            () => Assert.Equal(new QuotaJudgement(1.0m, 0.6m), fires),
            () => Assert.True(fires.Fires),
            () => Assert.Equal(new QuotaJudgement(0.3m, -0.7m), doesNot),
            () => Assert.False(doesNot.Fires));
    }

    /// <summary>
    /// The exclusions, either sign: a row re-posted at the same hours whose days rose (+0.0572) or fell (-0.0572) is not judged (J 0,
    /// Gated 0); a row lowered to fewer hours whose days ROSE (3.0 h now 0.9, was 3.7 h 0.5: +0.4) is not judged either.
    /// </summary>
    [Fact]
    public void SameHoursRepostEitherSign_AndALoweredRowWhoseDaysRose_AreNotJudged()
    {
        var rose = QuotaUseDeriver.JudgeChange([Repost(3.7m, 0.5286m, 3.7m, 0.4714m)]);
        var fell = QuotaUseDeriver.JudgeChange([Repost(3.7m, 0.4714m, 3.7m, 0.5286m)]);
        var loweredButRose = QuotaUseDeriver.JudgeChange([Repost(3.0m, 0.9m, 3.7m, 0.5m)]);

        Assert.Multiple(
            () => Assert.Equal(new QuotaJudgement(0m, 0m), rose),
            () => Assert.Equal(new QuotaJudgement(0m, 0m), fell),
            () => Assert.Equal(new QuotaJudgement(0m, 0m), loweredButRose),
            () => Assert.False(rose.Fires));
    }
}
