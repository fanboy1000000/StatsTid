using StatsTid.Infrastructure;

namespace StatsTid.Tests.Unit.Worklist;

/// <summary>
/// S150 / TASK-15071-T (AC-3.5, "no row is blocked") - the worklist's "cannot recalculate" marker derives NOTHING for
/// any trigger kind on any date, including the agreement-code change that the retired week rule blocked.
///
/// <para>
/// <b>In plain language.</b> Payroll pays a month part by part, on the days each part holds, so an agreement change
/// dated in the middle of a week no longer makes the month impossible to recalculate (ADR-043 stage 1, the pay path
/// of ADR-043 D1). HR's follow-up list therefore never shows a month as blocked. Expected values come from that rule,
/// derived by hand per date below, never from a run of the code.
/// </para>
///
/// <para>
/// The mechanism itself (the field, the refusal of RECALCULATED on a blocked row, the stamp) stays until TASK-15092
/// (R-D91); these facts pin only that no trigger can switch it on. The facts that exercised the week test, the
/// predicate comparison and the two registered drifts between the worklist's week test and payroll's are retired:
/// there is no week test left to compare, so the drifts (the worklist knew no employment window; a hire's first
/// agreement row looked like a change) have nothing to disagree about.
/// </para>
/// </summary>
public sealed class BackdateWorklistResidualDerivationTests
{
    private static string? Derive(string kind, DateOnly effectiveFrom, int year, int month) =>
        BackdateWorklistDerivation.RecalcBlockedByForTrigger(kind, effectiveFrom, year, month);

    // -- Non-agreement triggers derive no block ------------------------------------------------

    [Theory]
    [InlineData(WorklistTriggerKinds.ProfileChange)]
    [InlineData(WorklistTriggerKinds.EmploymentCategoryChange)]
    public void ProfileAndCategoryChangeInsideExportedMonth_DeriveNoBlock(string kind)
    {
        // R (kept): Wed 15 Apr 2026 is strictly inside April.
        Assert.Null(Derive(kind, new DateOnly(2026, 4, 15), 2026, 4));
    }

    [Fact]
    public void AgreementChange_MondayInsideMonth_DerivesNoBlock()
    {
        // R (kept): Mon 13 Apr 2026 starts a clean week.
        Assert.Null(Derive(WorklistTriggerKinds.AgreementCodeChange, new DateOnly(2026, 4, 13), 2026, 4));
    }

    // -- The agreement change on the days the retired week rule blocked -------------------------

    /// <summary><b>F (Unit).</b> Wed 15 Apr 2026, inside April's week Mon 13 - Sun 19 Apr: no block.
    /// <para><b>Red conditions.</b> On the TASK-15071 base (<c>f31d9397</c>) the agreement arm answers <c>QUAL-209</c>
    /// for a non-Monday inside a week the month settled, so <c>Assert.Null</c> fails. Mutation <c>15071-T/L-3</c>.</para></summary>
    [Fact]
    public void AgreementChange_MidWeekInsideMonth_DerivesNoBlock()
    {
        Assert.Null(Derive(WorklistTriggerKinds.AgreementCodeChange, new DateOnly(2026, 4, 15), 2026, 4));
    }

    /// <summary><b>F (Unit).</b> Tuesday 8 September 2026 on September's row (the brief's date; ADR-043 stage 1): no block.
    /// <para><b>Red conditions.</b> Base: <c>QUAL-209</c>. Mutation <c>15071-T/L-3</c>.</para></summary>
    [Fact]
    public void AgreementChange_Tue8September2026_OnSeptembersRow_DerivesNoBlock()
    {
        var change = new DateOnly(2026, 9, 8);
        Assert.Equal(DayOfWeek.Tuesday, change.DayOfWeek);
        Assert.Null(Derive(WorklistTriggerKinds.AgreementCodeChange, change, 2026, 9));
    }

    /// <summary><b>F (Unit).</b> Wed 1 Apr 2026, a weekday 1st inside April's opening week: no block.
    /// <para><b>Red conditions.</b> Base: <c>QUAL-209</c>. Mutation <c>15071-T/L-3</c>.</para></summary>
    [Fact]
    public void AgreementChange_WeekdayFirst_DerivesNoBlock()
    {
        var change = new DateOnly(2026, 4, 1);
        Assert.Equal(DayOfWeek.Wednesday, change.DayOfWeek);
        Assert.Null(Derive(WorklistTriggerKinds.AgreementCodeChange, change, 2026, 4));
    }

    /// <summary><b>F (Unit).</b> Tue 29 Sep 2026 (a day of the week Mon 28 Sep - Sun 4 Oct) carried on OCTOBER's row,
    /// which only the retired reach put it on: no block.
    /// <para><b>Red conditions.</b> Base: <c>QUAL-209</c>. Mutation <c>15071-T/L-3</c>.</para></summary>
    [Fact]
    public void AgreementChange_Tue29September_OnOctobersRow_DerivesNoBlock()
    {
        var change = new DateOnly(2026, 9, 29);
        Assert.Equal(DayOfWeek.Tuesday, change.DayOfWeek);
        Assert.Null(Derive(WorklistTriggerKinds.AgreementCodeChange, change, 2026, 10));
    }

    /// <summary>
    /// <b>F (Unit).</b> The old matrix of dates (April and September 2026, Mondays, mid-week days, weekday 1sts, context
    /// days of the neighbouring months, the last day of a month) for the agreement-code change: every row answers null,
    /// by hand, because no date blocks any more.
    /// <para><b>Red conditions.</b> Base: the six rows that were <c>true</c> in the retired matrix answer <c>QUAL-209</c>
    /// and fail <c>Assert.Null</c>. Mutation <c>15071-T/L-3</c> turns the same six red.</para>
    /// </summary>
    [Theory]
    [InlineData(2026, 4, 2026, 4, 13)]
    [InlineData(2026, 4, 2026, 4, 15)]
    [InlineData(2026, 4, 2026, 4, 1)]
    [InlineData(2026, 4, 2026, 3, 31)]
    [InlineData(2026, 4, 2026, 3, 30)]
    [InlineData(2026, 4, 2026, 4, 30)]
    [InlineData(2026, 9, 2026, 9, 14)]
    [InlineData(2026, 9, 2026, 9, 16)]
    [InlineData(2026, 9, 2026, 9, 1)]
    [InlineData(2026, 9, 2026, 8, 31)]
    [InlineData(2026, 10, 2026, 9, 29)]
    public void AgreementChange_AnyDate_DerivesNoBlock(int year, int month, int dateYear, int dateMonth, int dateDay)
    {
        Assert.Null(Derive(WorklistTriggerKinds.AgreementCodeChange, new DateOnly(dateYear, dateMonth, dateDay), year, month));
    }
}
