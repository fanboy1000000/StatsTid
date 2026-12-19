using System.Globalization;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Regression.PayPin;

/// <summary>
/// S148 / TASK-14800 (PIN-1b, R-4); canonical text v2 by S150 / TASK-15082 — the canonicaliser that makes PIN-1's golden text can fail.
///
/// <para>
/// <b>Why this exists, in plain language.</b> PIN-1 compares what payroll produced with a recorded text. If the
/// text-maker silently left out a field (the amount, say), two payslips that differ in that field would give the same
/// text, and the pin could never notice a pay change in it. These facts break that on purpose: two lines that differ in
/// only one field must give different texts, and each text must be exactly the one the format says (the format is
/// written out in <see cref="PayLineCanonicaliser"/>'s comment, and the expected strings below are written from it by
/// hand, not produced by the code).
/// </para>
///
/// <para>
/// <b>Kind: N</b> (names a type this sprint creates). Not Docker; runs in the local gate (BC-P13).
/// </para>
/// </summary>
public sealed class PayLineCanonicaliserTests
{
    private static PayrollExportLine Line(decimal amount = 1000.50m, DateOnly? periodEnd = null) => new()
    {
        EmployeeId = "E1",
        WageType = "SLS_0110",
        Hours = 7.40m,
        Amount = amount,
        PeriodStart = new DateOnly(2026, 6, 1),
        PeriodEnd = periodEnd ?? new DateOnly(2026, 6, 30),
        OkVersion = "OK26",
        SourceRuleId = "R1",
        SourceTimeType = "NORMAL_HOURS",
        ManifestId = Guid.NewGuid(),
    };

    private static string Text(PayrollExportLine line) =>
        PayLineCanonicaliser.Canonicalise(Array.Empty<string>(), new[] { line }, Array.Empty<PayRecord>());

    /// <summary>
    /// Two lines that differ only in <c>Amount</c> give different texts, each exactly the format's text.
    ///
    /// <para><b>Kind: N.</b> <b>Red conditions:</b> mutation M-1a, the canonicaliser drops <c>Amount</c> from the line
    /// row: both exact-text assertions fail (the rows lose their <c>|1000.5</c> / <c>|2000.5</c> column) and the two
    /// texts become equal.</para>
    /// </summary>
    [Fact]
    public void LinesDifferingOnlyInAmount_GiveDifferentText()
    {
        var low = Text(Line(amount: 1000.50m));
        var high = Text(Line(amount: 2000.50m));

        Assert.Equal("line|E1|2026-06-01|2026-06-30|SLS_0110|R1|NORMAL_HOURS|7.4|1000.5|OK26\n", low);
        Assert.Equal("line|E1|2026-06-01|2026-06-30|SLS_0110|R1|NORMAL_HOURS|7.4|2000.5|OK26\n", high);
        Assert.NotEqual(low, high);
    }

    /// <summary>
    /// The header's bytes do not depend on the machine's culture or calendar.
    ///
    /// <para><b>Kind: R</b> (today's behaviour under the invariant culture is kept). <b>Red conditions:</b> a
    /// culture-dependent format in the header: under <c>th-TH</c> (Buddhist calendar, Thai digits possible) the reference
    /// date or a number prints differently from the invariant text.</para>
    /// </summary>
    [Fact]
    public void Header_IsCultureInvariant()
    {
        string[] Build() => PayLineCanonicaliser.Header(
            "smoke", new DateOnly(2026, 1, 15), 2025, 12, 47, 3, 3, 3, 1234);

        var original = CultureInfo.CurrentCulture;
        string[] invariant, thai;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            invariant = Build();
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");
            thai = Build();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        Assert.Equal("world: scale=smoke referenceDate=2026-01-15 activityMonth=2025-12 seed=47", invariant[1]);
        Assert.Equal(invariant, thai);
    }

    /// <summary>
    /// The text depends only on the lines' values, not on the order they arrive in. The set holds two lines identical
    /// except <c>PeriodEnd</c>, and two identical except a null versus an empty <c>SourceRuleId</c> (which print
    /// differently).
    ///
    /// <para><b>Kind: R.</b> The tie-breakers (the period end, then the printed line) are appended after the brief's
    /// sort keys, so lines those keys already order keep their order. <b>Red conditions:</b> input order leaking into the
    /// output: with no tie-breaker the forward and reversed inputs print the tied pairs in different orders.</para>
    /// </summary>
    [Fact]
    public void ReversedInput_GivesIdenticalText()
    {
        PayrollExportLine L(DateOnly end, string? rule) => new()
        {
            EmployeeId = "E1", WageType = "SLS_0110", Hours = 7.4m, Amount = 100m,
            PeriodStart = new DateOnly(2026, 6, 1), PeriodEnd = end, OkVersion = "OK26",
            SourceRuleId = rule, SourceTimeType = "NORMAL_HOURS",
        };
        var set = new[]
        {
            L(new DateOnly(2026, 6, 30), "R1"),
            L(new DateOnly(2026, 6, 29), "R1"),
            L(new DateOnly(2026, 6, 30), null),
            L(new DateOnly(2026, 6, 30), ""),
        };

        var forward = PayLineCanonicaliser.Canonicalise(Array.Empty<string>(), set, Array.Empty<PayRecord>());
        var reversed = PayLineCanonicaliser.Canonicalise(Array.Empty<string>(), set.Reverse(), Array.Empty<PayRecord>());

        Assert.Equal(
            "line|E1|2026-06-01|2026-06-30|SLS_0110||NORMAL_HOURS|7.4|100|OK26\n" +
            "line|E1|2026-06-01|2026-06-30|SLS_0110|~|NORMAL_HOURS|7.4|100|OK26\n" +
            "line|E1|2026-06-01|2026-06-29|SLS_0110|R1|NORMAL_HOURS|7.4|100|OK26\n" +
            "line|E1|2026-06-01|2026-06-30|SLS_0110|R1|NORMAL_HOURS|7.4|100|OK26\n",
            forward);
        Assert.Equal(forward, reversed);
    }

    /// <summary>
    /// Two lines that differ only in <c>PeriodEnd</c> give different texts, each exactly the format's text.
    ///
    /// <para><b>Kind: N.</b> <b>Red conditions:</b> mutation M-1b, the canonicaliser drops <c>PeriodEnd</c> from the
    /// line row: both exact-text assertions fail (the row loses its end-date column) and the two texts become
    /// equal.</para>
    /// </summary>
    [Fact]
    public void LinesDifferingOnlyInPeriodEnd_GiveDifferentText()
    {
        var month = Text(Line(periodEnd: new DateOnly(2026, 6, 30)));
        var shorter = Text(Line(periodEnd: new DateOnly(2026, 6, 29)));

        Assert.Equal("line|E1|2026-06-01|2026-06-30|SLS_0110|R1|NORMAL_HOURS|7.4|1000.5|OK26\n", month);
        Assert.Equal("line|E1|2026-06-01|2026-06-29|SLS_0110|R1|NORMAL_HOURS|7.4|1000.5|OK26\n", shorter);
        Assert.NotEqual(month, shorter);
    }

    // ---- Canonical text v2: the record line (the nine flex columns and result_norm) and the header's version line ----

    /// <summary>An employee-month with every member set; its text is <see cref="EveryMemberText"/>.</summary>
    private static readonly PayRecord EveryMember = new(
        "E1", 2026, 6, Opening: 8m, Closing: 0m, Provenance: "CHAINED",
        FlexCapState: "FORFEITED", FlexCapRemovedHours: 4m, FlexExitKind: "LEAVER", FlexExitDate: new DateOnly(2026, 6, 17),
        FlexExitForfeitedHours: 10m, FlexExitDeficitHours: 2.5m, FlexMinusCapBreachHours: 1.5m,
        FlexDailyCapExcessHours: 0.25m, FlexMembershipStretches: "2026-06-01..2026-06-17 ON; 2026-06-18..2026-07-01 OFF",
        ResultNorm: 96.20m);

    // Written by hand from the format comment in PayLineCanonicaliser: v1's six fields, the nine columns in the table's
    // order each spelled as its column name, then result_norm; numbers without trailing zeros.
    private const string EveryMemberText =
        "record|E1|2026-06|opening=8|closing=0|provenance=CHAINED|flex_cap_state=FORFEITED|flex_cap_removed_hours=4" +
        "|flex_exit_kind=LEAVER|flex_exit_date=2026-06-17|flex_exit_forfeited_hours=10|flex_exit_deficit_hours=2.5" +
        "|flex_minus_cap_breach_hours=1.5|flex_daily_cap_excess_hours=0.25" +
        "|flex_membership_stretches=2026-06-01..2026-06-17 ON; 2026-06-18..2026-07-01 OFF|result_norm=96.2\n";

    private static string RecordText(PayRecord record) =>
        PayLineCanonicaliser.Canonicalise(Array.Empty<string>(), Array.Empty<PayrollExportLine>(), new[] { record });

    /// <summary>
    /// A record with every member set prints exactly the v2 record line.
    ///
    /// <para><b>Kind: N.</b> <b>Red conditions:</b> mutation 15082/L-1 … L-10, the canonicaliser omits one of the ten
    /// new members (each in turn): the text loses that member's <c>|name=value</c> and the exact comparison fails.</para>
    /// </summary>
    [Fact]
    public void RecordLine_EveryMemberSet_IsTheV2Text() =>
        Assert.Equal(EveryMemberText, RecordText(EveryMember));

    /// <summary>
    /// A record whose nullable members are all null prints a tilde in each.
    ///
    /// <para><b>Kind: N.</b> <b>Red conditions:</b> mutation 15082/L-11, a null prints empty instead of <c>~</c>: every
    /// <c>=~</c> in the expected line becomes <c>=</c> and the comparison fails.</para>
    /// </summary>
    [Fact]
    public void RecordLine_NullMembers_PrintTilde() =>
        Assert.Equal(
            "record|E1|2026-06|opening=~|closing=~|provenance=~|flex_cap_state=~|flex_cap_removed_hours=~|flex_exit_kind=~" +
            "|flex_exit_date=~|flex_exit_forfeited_hours=~|flex_exit_deficit_hours=~|flex_minus_cap_breach_hours=~" +
            "|flex_daily_cap_excess_hours=~|flex_membership_stretches=~|result_norm=~\n",
            RecordText(new PayRecord("E1", 2026, 6, null, null, null, null, null, null, null, null, null, null, null, null, null)));

    private static PayRecord Vary(string member) => member switch
    {
        "flex_cap_state" => EveryMember with { FlexCapState = "PAID_1_1" },
        "flex_cap_removed_hours" => EveryMember with { FlexCapRemovedHours = 5.5m },
        "flex_exit_kind" => EveryMember with { FlexExitKind = "LEFT_SCHEME" },
        "flex_exit_date" => EveryMember with { FlexExitDate = new DateOnly(2026, 6, 18) },
        "flex_exit_forfeited_hours" => EveryMember with { FlexExitForfeitedHours = 11m },
        "flex_exit_deficit_hours" => EveryMember with { FlexExitDeficitHours = 3.5m },
        "flex_minus_cap_breach_hours" => EveryMember with { FlexMinusCapBreachHours = 2m },
        "flex_daily_cap_excess_hours" => EveryMember with { FlexDailyCapExcessHours = 1.75m },
        "flex_membership_stretches" => EveryMember with { FlexMembershipStretches = "2026-06-01..2026-07-01 ON" },
        "result_norm" => EveryMember with { ResultNorm = 162.80m },
        _ => throw new ArgumentOutOfRangeException(nameof(member), member, null),
    };

    /// <summary>
    /// Two records equal but for one new member give different texts, and the text holds that member's changed field
    /// exactly as the format spells it (the delimiter after it is part of the expectation, so a field cannot pass by
    /// matching a longer one).
    ///
    /// <para><b>Kind: N.</b> <b>Red conditions:</b> the mutation that omits that member (15082/L-1 … L-10): the two
    /// texts become equal and the field is missing, so exactly that row fails (the exact-text facts above fail too).
    /// The first assertion compares with the base record's text computed under the same code, so it fails under that
    /// omission by itself.</para>
    /// </summary>
    [Theory]
    [InlineData("flex_cap_state", "|flex_cap_state=PAID_1_1|")]
    [InlineData("flex_cap_removed_hours", "|flex_cap_removed_hours=5.5|")]
    [InlineData("flex_exit_kind", "|flex_exit_kind=LEFT_SCHEME|")]
    [InlineData("flex_exit_date", "|flex_exit_date=2026-06-18|")]
    [InlineData("flex_exit_forfeited_hours", "|flex_exit_forfeited_hours=11|")]
    [InlineData("flex_exit_deficit_hours", "|flex_exit_deficit_hours=3.5|")]
    [InlineData("flex_minus_cap_breach_hours", "|flex_minus_cap_breach_hours=2|")]
    [InlineData("flex_daily_cap_excess_hours", "|flex_daily_cap_excess_hours=1.75|")]
    [InlineData("flex_membership_stretches", "|flex_membership_stretches=2026-06-01..2026-07-01 ON")]
    [InlineData("result_norm", "|result_norm=162.8\n")]
    public void RecordsDifferingInOneMember_GiveDifferentText(string member, string changedField)
    {
        var varied = RecordText(Vary(member));

        Assert.NotEqual(RecordText(EveryMember), varied);
        Assert.Contains(changedField, varied, StringComparison.Ordinal);
    }

    /// <summary>
    /// The header's first line names the text's version, so a v1 golden can never pass for v2. The other five lines keep
    /// their v1 spelling.
    ///
    /// <para><b>Kind: F.</b> <b>Red conditions:</b> on the base the canonicaliser printed <c>pay-pin-golden v1</c>, so the
    /// first assertion fails there; at the tip, mutation 15082/L-12 (the line reads v1 again) turns it red.</para>
    /// </summary>
    [Fact]
    public void Header_FirstLine_IsPayPinGoldenV2()
    {
        var header = PayLineCanonicaliser.Header("smoke", new DateOnly(2026, 1, 15), 2025, 12, 47, 3, 3, 3, 78);

        Assert.Equal("pay-pin-golden v2", header[0]);
        Assert.Equal("manifestApprovedMonths: 3", header[2]);
        Assert.Equal("loaderPeriodsApproved: 3", header[3]);
        Assert.Equal("monthsCalculated: 3", header[4]);
        Assert.Equal("lines: 78", header[5]);
    }
}
