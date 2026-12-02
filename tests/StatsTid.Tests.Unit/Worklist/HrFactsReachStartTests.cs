using StatsTid.Infrastructure;

namespace StatsTid.Tests.Unit.Worklist;

/// <summary>
/// S150 TASK-15012-T (AC-1.2; P-9, REF:170; R2, R5; R-D27) - the first day of an HR-facts write's reach: one day before the earliest
/// day whose resolved flex-scheme membership differs between the person's timeline before the write and after it.
///
/// <para>
/// <b>In plain language.</b> When HR changes whether a person is on the flex scheme, the months already paid that the change touches
/// are listed for correction. The listing starts one day before the first day whose membership changed, because leaving the scheme
/// settles the balance on the last day on it: off from Monday 1 June 2026 settles on Sunday 31 May. A change that alters no day's
/// membership (the regime only, or "not recorded" turned into an explicit "on") starts nothing. These facts pin the function for each
/// write kind (create, in-place update, supersede, void, replace) and for what is not a change.
/// </para>
///
/// <para>
/// <b>Expected values come from the spec</b> (REF:170's reach rule R2, R5's reading of null and no row as "on", REF:195), derived by
/// hand: a day's membership is the covering ACTIVE row's flag with the latest start, null read as on, no row read as on; the answer is
/// the first differing day minus one, or null. Every date is a literal whose weekday was checked: Monday 2 March 2026, Monday 1 June
/// 2026, Sunday 31 May 2026, Wednesday 1 July 2026, Tuesday 30 June 2026, Wednesday 15 July 2026. Kind <b>N</b>: the function is created
/// by the sprint; RED is proved by mutation M-16 (<c>day.AddDays(-1)</c> becomes <c>day</c>) and the task-local mutations named per fact,
/// never by reverting.
/// </para>
/// </summary>
public sealed class HrFactsReachStartTests
{
    private const string Person = "emp-s150-reach";

    private static readonly DateOnly Mar2 = new(2026, 3, 2);
    private static readonly DateOnly Jun1 = new(2026, 6, 1);
    private static readonly DateOnly Jul1 = new(2026, 7, 1);
    private static readonly DateOnly Jul15 = new(2026, 7, 15);

    private static EmployeeHrFactsRow Row(DateOnly from, DateOnly? to, bool? flex, string status = "ACTIVE", string? regime = null) =>
        new(Guid.NewGuid(), Person, regime, flex, from, to, 1, status);

    private static IReadOnlyList<EmployeeHrFactsRow> Rows(params EmployeeHrFactsRow[] rows) => rows;

    /// <summary>
    /// <b>N (mutation M-16).</b> Create: no row before, "off from 1 June" after. The old timeline is on everywhere, so they differ from 1
    /// June; the day before is Sunday 31 May 2026.
    /// <para><b>Red conditions.</b> M-16 answers 1 June: the equality fails.</para>
    /// </summary>
    [Fact]
    public void Create_OffFrom1June_StartsOnSunday31May()
    {
        var after = Rows(Row(Jun1, null, false));

        Assert.Equal(new DateOnly(2026, 5, 31), BackdateWorklistDerivation.HrFactsReachStart(Rows(), after));
    }

    /// <summary>
    /// <b>N (mutation M-16).</b> Create, but on or "not recorded": the person was on everywhere before and is on after, so no day
    /// differs: null (nothing listed).
    /// <para><b>Red conditions.</b> Under <c>15012-T/L-1</c> (raw flags compared, null not read as on) the explicit-on create differs from
    /// "no row" (the flag true against none, both on by resolution): the first assertion fails with 31 May.</para>
    /// </summary>
    [Fact]
    public void Create_OnOrNotRecorded_ChangesNoDay_StartsNothing()
    {
        Assert.Null(BackdateWorklistDerivation.HrFactsReachStart(Rows(), Rows(Row(Jun1, null, true))));
        Assert.Null(BackdateWorklistDerivation.HrFactsReachStart(Rows(), Rows(Row(Jun1, null, null))));
    }

    /// <summary>
    /// <b>N (mutation M-16).</b> Supersede: an open row "on" from 2 March, then "on" until 1 June and "off" from 1 June. They differ from
    /// 1 June: Sunday 31 May 2026.
    /// <para><b>Red conditions.</b> M-16 answers 1 June.</para>
    /// </summary>
    [Fact]
    public void Supersede_OnThenOffFrom1June_StartsOnSunday31May()
    {
        var before = Rows(Row(Mar2, null, true));
        var after = Rows(Row(Mar2, Jun1, true), Row(Jun1, null, false));

        Assert.Equal(new DateOnly(2026, 5, 31), BackdateWorklistDerivation.HrFactsReachStart(before, after));
    }

    /// <summary>
    /// <b>N (mutation M-16).</b> In-place update, the undo (REF:301): an open row "off from 1 June" saved "on" at 1 June. The old
    /// timeline is off from 1 June, the new is on, so they differ from 1 June (before 1 June both are on): Sunday 31 May 2026, the
    /// month that holds the exit.
    /// <para><b>Red conditions.</b> M-16 answers 1 June.</para>
    /// </summary>
    [Fact]
    public void InPlaceUpdate_UndoOffFrom1June_StartsOnSunday31May()
    {
        var before = Rows(Row(Jun1, null, false));
        var after = Rows(Row(Jun1, null, true));

        Assert.Equal(new DateOnly(2026, 5, 31), BackdateWorklistDerivation.HrFactsReachStart(before, after));
    }

    /// <summary>
    /// <b>N (mutation M-16).</b> Void with a row before it: "on" [2 March, 1 July) and a scheduled "off" from 1 July; the void leaves "on"
    /// open and the scheduled row VOIDED. They differ from 1 July: Tuesday 30 June 2026.
    /// <para><b>Red conditions.</b> M-16 answers 1 July. Under <c>15012-T/L-3</c> (a voided row is counted) the voided "off" row still
    /// covers 1 July with the latest start, nothing differs, and the answer is null.</para>
    /// </summary>
    [Fact]
    public void Void_ScheduledOffFrom1July_StartsOnTuesday30June()
    {
        var before = Rows(Row(Mar2, Jul1, true), Row(Jul1, null, false));
        var after = Rows(Row(Mar2, null, true), Row(Jul1, null, false, status: "VOIDED"));

        Assert.Equal(new DateOnly(2026, 6, 30), BackdateWorklistDerivation.HrFactsReachStart(before, after));
    }

    /// <summary>
    /// <b>N (mutation M-16).</b> Void of the person's only row: "off from 1 July" before, the row VOIDED after (the person is on again
    /// by "no row"). They differ from 1 July: Tuesday 30 June 2026.
    /// <para><b>Red conditions.</b> M-16 answers 1 July; <c>15012-T/L-3</c> answers null.</para>
    /// </summary>
    [Fact]
    public void Void_OnlyRowOffFrom1July_StartsOnTuesday30June()
    {
        var before = Rows(Row(Jul1, null, false));
        var after = Rows(Row(Jul1, null, false, status: "VOIDED"));

        Assert.Equal(new DateOnly(2026, 6, 30), BackdateWorklistDerivation.HrFactsReachStart(before, after));
    }

    /// <summary>
    /// <b>N (mutation M-16).</b> Replace: "on" [2 March, 1 July) and a scheduled "off" from 1 July, replaced by "off" from 15 July (the row
    /// before now ends 15 July, the old scheduled row VOIDED). They differ on 1 to 14 July, the first being 1 July: Tuesday 30 June 2026.
    /// <para><b>Red conditions.</b> M-16 answers 1 July.</para>
    /// </summary>
    [Fact]
    public void Replace_OffFrom1JulyBecomesOffFrom15July_StartsOnTuesday30June()
    {
        var before = Rows(Row(Mar2, Jul1, true), Row(Jul1, null, false));
        var after = Rows(Row(Mar2, Jul15, true), Row(Jul1, null, false, status: "VOIDED"), Row(Jul15, null, false));

        Assert.Equal(new DateOnly(2026, 6, 30), BackdateWorklistDerivation.HrFactsReachStart(before, after));
    }

    /// <summary>
    /// <b>R.</b> A regime-only edit changes no day's membership: an open row "on" with <c>OVERTIME</c>, superseded from 1 June by "on"
    /// with <c>EXEMPT</c>, starts nothing (REF:269 item 8).
    /// <para><b>Red conditions (R, not F).</b> A pin: no mutation is claimed (L-1 compares flags only, so it leaves this fact green). A
    /// comparison that treated any differing row value as a difference would answer 31 May.</para>
    /// </summary>
    [Fact]
    public void RegimeOnlyEdit_ChangesNoDay_StartsNothing()
    {
        var before = Rows(Row(Mar2, null, true, regime: "OVERTIME"));
        var after = Rows(Row(Mar2, Jun1, true, regime: "OVERTIME"), Row(Jun1, null, true, regime: "EXEMPT"));

        Assert.Null(BackdateWorklistDerivation.HrFactsReachStart(before, after));
    }

    /// <summary>
    /// <b>N (mutation <c>15012-T/L-1</c>).</b> "Not recorded" turned into an explicit "on" (and back) changes no day: a row from 1 June
    /// with a null flag saved with <c>true</c>, and the reverse, start nothing.
    /// <para><b>Red conditions.</b> Under <c>15012-T/L-1</c> (raw flags compared) null against true differs on 1 June: 31 May.</para>
    /// </summary>
    [Fact]
    public void NullToExplicitOn_AndBack_ChangeNoDay_StartNothing()
    {
        Assert.Null(BackdateWorklistDerivation.HrFactsReachStart(Rows(Row(Jun1, null, null)), Rows(Row(Jun1, null, true))));
        Assert.Null(BackdateWorklistDerivation.HrFactsReachStart(Rows(Row(Jun1, null, true)), Rows(Row(Jun1, null, null))));
    }

    /// <summary>
    /// <b>N (mutation M-16).</b> The earliest differing day, not the write's own date: "on" from 2 March, "off" from 1 April, becomes "on"
    /// from 2 March (the later "off" removed, as a void of the second row would). They differ from 1 April: Tuesday 31 March 2026, the
    /// first differing day less one.
    /// <para><b>Red conditions.</b> M-16 answers 1 April.</para>
    /// </summary>
    [Fact]
    public void FirstDifferingDayWins_NotTheLastBoundary()
    {
        var apr1 = new DateOnly(2026, 4, 1);
        var before = Rows(Row(Mar2, apr1, true), Row(apr1, null, false));
        var after = Rows(Row(Mar2, null, true), Row(apr1, null, false, status: "VOIDED"));

        Assert.Equal(new DateOnly(2026, 3, 31), BackdateWorklistDerivation.HrFactsReachStart(before, after));
    }

    /// <summary>
    /// <b>N (mutation <c>15012-T/L-2</c>).</b> A day where a row ENDS and no row starts: a row "off" [2 March, 1 June) extended to
    /// [2 March, 15 June). Before, 1 June has no covering row (on); after, it is off. They differ from 1 June: Sunday 31 May 2026.
    /// <para><b>Red conditions.</b> Under <c>15012-T/L-2</c> (only row starts are tested) the only start is 2 March, where both are off:
    /// the answer is null.</para>
    /// </summary>
    [Fact]
    public void ADayWhereARowEnds_IsTested_NotOnlyRowStarts()
    {
        var before = Rows(Row(Mar2, Jun1, false));
        var after = Rows(Row(Mar2, new DateOnly(2026, 6, 15), false));

        Assert.Equal(new DateOnly(2026, 5, 31), BackdateWorklistDerivation.HrFactsReachStart(before, after));
    }

    /// <summary>
    /// <b>R.</b> Identical timelines: an open "on" row and a VOIDED open "off" row from 1 June, the same before and after the write,
    /// start nothing.
    /// <para><b>Red conditions (R, not F).</b> A pin: no mutation is claimed; a function that answered a day for equal timelines is wrong.</para>
    /// </summary>
    [Fact]
    public void IdenticalTimelines_StartNothing()
    {
        var rows = Rows(Row(Mar2, null, true), Row(Jun1, null, false, status: "VOIDED"));

        Assert.Null(BackdateWorklistDerivation.HrFactsReachStart(rows, rows));
    }

    /// <summary>
    /// <b>N (mutation <c>15012-T/L-3</c>).</b> A row VOIDED by the write is not a change by itself: a person with an open "on" row gains a
    /// VOIDED "off" row from 1 June (nothing else moves). The voided row is skipped as every reader skips it, so no day differs.
    /// <para><b>Red conditions.</b> Under <c>15012-T/L-3</c> (voided rows counted) the voided "off" row has the latest start and
    /// resolves as off from 1 June: the answer is 31 May and <c>Assert.Null</c> fails.</para>
    /// </summary>
    [Fact]
    public void ARowThatIsOnlyVoided_ChangesNoDay_StartsNothing()
    {
        var before = Rows(Row(Mar2, null, true));
        var after = Rows(Row(Mar2, null, true), Row(Jun1, null, false, status: "VOIDED"));

        Assert.Null(BackdateWorklistDerivation.HrFactsReachStart(before, after));
    }
}
