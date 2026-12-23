using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Payroll;

/// <summary>
/// S153 / TASK-15312-T (QUAL-347; REF section 3; plan contract C4; P-13, P-13b) - the correction compares two sets of export
/// lines PART BY PART.
///
/// <para>
/// A line's key is pay code, part start, part end, OK version and pay type. All lines with the same key are added together;
/// a key whose hours or amount changed gives one correction line, where "corrected" is the new total for that key (0 = gone).
/// Every expected figure below is REF's arithmetic, written by hand. <b>Gate</b>: needs <c>CorrectionLineBuilder</c>, so
/// each test names the mutation that must fail it.
/// </para>
/// </summary>
public sealed class CorrectionLineBuilderTests
{
    private const string Emp = "EMP-S153-BUILDER";
    private const string Normal = "NORMAL_HOURS";
    private const string NormRule = "NORM_CHECK_37H";
    private const string FlexRule = "FLEX_BALANCE";
    private const string FlexPayout = "FLEX_PAYOUT";

    private static readonly DateOnly Jun01 = new(2026, 6, 1);
    private static readonly DateOnly Jun14 = new(2026, 6, 14);
    private static readonly DateOnly Jun15 = new(2026, 6, 15);
    private static readonly DateOnly Jun16 = new(2026, 6, 16);
    private static readonly DateOnly Jun17 = new(2026, 6, 17);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);

    // ── The worked example (P-13) ─────────────────────────────────────────

    /// <summary>
    /// REF's correction 1: 2 h move from 12 June to 15 June. Ten equal 7.4 h lines in 1-14 (74.00) and twelve in 15-30
    /// (88.80); corrected: 72.00 (one day 5.4) and 90.80 (one day 9.4).
    /// <b>Mutations:</b> leave out part start or end from the key (no line, or one); send the difference as "corrected".
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void WorkedExample_Correction1_HoursMovedBetweenParts()
    {
        var current = Days(Jun01, Jun14, 10, 7.4m).Concat(Days(Jun15, Jun30, 12, 7.4m)).ToList();
        var corrected = Days(Jun01, Jun14, 9, 7.4m).Append(Line(5.4m, Jun01, Jun14))
            .Concat(Days(Jun15, Jun30, 11, 7.4m)).Append(Line(9.4m, Jun15, Jun30)).ToList();

        var lines = CorrectionLineBuilder.Build(Emp, current, corrected);

        Assert.Equal(
            new[]
            {
                ("SLS_0110", Jun01, Jun14, "OK26", (string?)Normal, 74.00m, 72.00m, -2.00m),
                ("SLS_0110", Jun15, Jun30, "OK26", Normal, 88.80m, 90.80m, 2.00m),
            },
            lines.Select(Shape).ToArray());
        Assert.Equal(
            new[] { (14800.00m, 14400.00m, -400.00m), (17760.00m, 18160.00m, 400.00m) },
            lines.Select(l => (l.OriginalAmount, l.CorrectedAmount, l.DifferenceAmount)).ToArray());
        Assert.All(lines, l => Assert.Equal(Emp, l.EmployeeId));
    }

    /// <summary>
    /// REF's correction 2: the transfer was really on 17 June. 1-14 (72.00) and 15-30 (90.80) go to 0; 1-16 is 88.80 and
    /// 17-30 is 74.00. The month is 162.80 throughout. <b>Mutation:</b> leave out the lines for a vanished key.
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void WorkedExample_Correction2_OldPartsGoToZeroAndNewPartsComeIn()
    {
        var current = new[] { Line(72.00m, Jun01, Jun14), Line(90.80m, Jun15, Jun30) };
        var corrected = new[] { Line(88.80m, Jun01, Jun16), Line(74.00m, Jun17, Jun30) };

        var lines = CorrectionLineBuilder.Build(Emp, current, corrected);

        Assert.Equal(
            new[]
            {
                ("SLS_0110", Jun01, Jun14, "OK26", (string?)Normal, 72.00m, 0m, -72.00m),
                ("SLS_0110", Jun01, Jun16, "OK26", Normal, 0m, 88.80m, 88.80m),
                ("SLS_0110", Jun15, Jun30, "OK26", Normal, 90.80m, 0m, -90.80m),
                ("SLS_0110", Jun17, Jun30, "OK26", Normal, 0m, 74.00m, 74.00m),
            },
            lines.Select(Shape).ToArray());
        Assert.Equal(0m, CorrectionLineBuilder.NetChangedHours(current, corrected));
    }

    /// <summary>Hours moved between OK versions with an equal total. <b>Mutation:</b> leave the OK version out of the key.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void HoursMovedBetweenOkVersions_EqualTotal_GivesBothLines()
    {
        var lines = CorrectionLineBuilder.Build(
            Emp,
            new[] { Line(10.00m, ok: "OK24"), Line(20.00m, ok: "OK26") },
            new[] { Line(12.00m, ok: "OK24"), Line(18.00m, ok: "OK26") });

        Assert.Equal(
            new[] { ("OK24", 10.00m, 12.00m, 2.00m), ("OK26", 20.00m, 18.00m, -2.00m) },
            lines.Select(l => (l.OkVersion, l.OriginalHours, l.CorrectedHours, l.DifferenceHours)).ToArray());
    }

    /// <summary>A part removed says 0; a part added says "original 0"; an unchanged part gives no line.
    /// <b>Mutation:</b> iterate only the corrected keys, or only the current ones.</summary>
    [Theory]
    [Trait("S153", "GATE")]
    [InlineData(true, 88.80, 0, -88.80)]
    [InlineData(false, 0, 88.80, 88.80)]
    public void PartRemovedOrAdded(bool removed, double original, double correctedHours, double difference)
    {
        var both = new[] { Line(74.00m, Jun01, Jun14), Line(88.80m, Jun15, Jun30) };
        var one = new[] { Line(74.00m, Jun01, Jun14) };

        var lines = CorrectionLineBuilder.Build(Emp, removed ? both : one, removed ? one : both);

        var line = Assert.Single(lines);
        Assert.Equal((Jun15, Jun30, (decimal)original, (decimal)correctedHours, (decimal)difference),
            (line.PeriodStart, line.PeriodEnd, line.OriginalHours, line.CorrectedHours, line.DifferenceHours));
    }

    /// <summary>A sick day turned into parental leave: same pay code <c>SLS_0540</c>, different pay type.
    /// <b>Mutation:</b> leave the pay type out of the key: no line.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void SickDayBecomesParentalLeave()
    {
        var lines = CorrectionLineBuilder.Build(
            Emp,
            new[] { Line(7.4m, code: "SLS_0540", type: "SICK_DAY", rule: "ABSENCE_CALC") },
            new[] { Line(7.4m, code: "SLS_0540", type: "PARENTAL_LEAVE", rule: "ABSENCE_CALC") });

        Assert.Equal(
            new[]
            {
                ("SLS_0540", Jun01, Jun30, "OK26", (string?)"PARENTAL_LEAVE", 0m, 7.4m, 7.4m),
                ("SLS_0540", Jun01, Jun30, "OK26", "SICK_DAY", 7.4m, 0m, -7.4m),
            },
            lines.Select(Shape).ToArray());
    }

    // ── Each of the five key fields ───────────────────────────────────────

    /// <summary>
    /// Two lines that differ in ONE key field only are two keys: the base key goes to 0 and the other comes in.
    /// <b>Mutation:</b> remove that field from the key: they are summed and no line appears.
    /// </summary>
    [Theory]
    [Trait("S153", "GATE")]
    [InlineData("WageType")]
    [InlineData("PeriodStart")]
    [InlineData("PeriodEnd")]
    [InlineData("OkVersion")]
    [InlineData("SourceTimeType")]
    public void EachKeyFieldAloneMakesADifferentKey(string field)
    {
        var baseLine = Line(7.4m);
        var other = field switch
        {
            "WageType" => Line(7.4m, code: "SLS_0210"),
            "PeriodStart" => Line(7.4m, start: Jun15),
            "PeriodEnd" => Line(7.4m, end: Jun14),
            "OkVersion" => Line(7.4m, ok: "OK24"),
            "SourceTimeType" => Line(7.4m, type: "ON_CALL_DUTY"),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };

        var lines = CorrectionLineBuilder.Build(Emp, new[] { baseLine }, new[] { other });

        Assert.Equal(2, lines.Count);
        var gone = Assert.Single(lines, l => l.CorrectedHours == 0m);
        var added = Assert.Single(lines, l => l.OriginalHours == 0m);
        Assert.Equal(KeyOf(baseLine), KeyOf(gone));
        Assert.Equal(KeyOf(other), KeyOf(added));
        Assert.Equal((7.4m, 7.4m), (gone.OriginalHours, added.CorrectedHours));
    }

    /// <summary>A missing pay type and an empty one are different keys, and null sorts first.
    /// <b>Mutation:</b> treat null as empty.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void NullAndEmptyPayTypeAreDifferentKeys_NullFirst()
    {
        var lines = CorrectionLineBuilder.Build(
            Emp, new[] { Line(7.4m, type: "") }, new[] { Line(7.4m, type: null) });

        Assert.Equal(
            new[] { ((string?)null, 0m, 7.4m), ("", 7.4m, 0m) },
            lines.Select(l => (l.SourceTimeType, l.OriginalHours, l.CorrectedHours)).ToArray());
    }

    // ── Sums, amounts, order, rule name ───────────────────────────────────

    /// <summary>Equal lines cannot be told apart, so they are added per key before comparing.
    /// <b>Mutation:</b> pair lines one by one, or compare as sets.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void LinesWithTheSameKeyAreAddedBeforeComparing()
    {
        Assert.Empty(CorrectionLineBuilder.Build(Emp, new[] { Line(7.4m), Line(7.4m) }, new[] { Line(14.8m) }));

        var line = Assert.Single(CorrectionLineBuilder.Build(Emp, new[] { Line(7.4m), Line(7.4m) }, new[] { Line(7.4m) }));
        Assert.Equal((14.8m, 7.4m, -7.4m), (line.OriginalHours, line.CorrectedHours, line.DifferenceHours));
    }

    /// <summary>Hours unchanged, amount changed: a line. Decimals equal by value (2.0 and 2.00): none.
    /// <b>Mutation:</b> compare hours only.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void AmountAloneMakesALine_AndEqualValuesMakeNone()
    {
        var line = Assert.Single(CorrectionLineBuilder.Build(
            Emp, new[] { Line(7.4m, amount: 1480.00m) }, new[] { Line(7.4m, amount: 1500.00m) }));
        Assert.Equal((7.4m, 7.4m, 0m, 1480.00m, 1500.00m, 20.00m),
            (line.OriginalHours, line.CorrectedHours, line.DifferenceHours,
                line.OriginalAmount, line.CorrectedAmount, line.DifferenceAmount));

        Assert.Empty(CorrectionLineBuilder.Build(Emp, new[] { Line(2.0m, amount: 2.0m) }, new[] { Line(2.00m, amount: 2.00m) }));
        Assert.Empty(CorrectionLineBuilder.Build(Emp, [], []));
    }

    /// <summary>Lines are ordered by pay code, part start, part end, OK version, pay type (ordinal).
    /// <b>Mutation:</b> keep the input order, or swap two sort fields.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void LinesAreOrdered()
    {
        var scrambled = new[]
        {
            Line(1m, code: "SLS_0210"),
            Line(1m, start: Jun15),
            Line(1m),
            Line(1m, end: Jun14),
            Line(1m, end: Jun14, ok: "OK24"),
            Line(1m, end: Jun14, ok: "OK24", type: "CARE_DAY"),
            Line(1m, start: Jun15, end: Jun17),
            Line(1m, end: Jun14, type: "CARE_DAY"),
        };

        var lines = CorrectionLineBuilder.Build(Emp, [], scrambled);

        Assert.Equal(
            new[]
            {
                ("SLS_0110", Jun01, Jun14, "OK24", (string?)"CARE_DAY"),
                ("SLS_0110", Jun01, Jun14, "OK24", Normal),
                ("SLS_0110", Jun01, Jun14, "OK26", "CARE_DAY"),
                ("SLS_0110", Jun01, Jun14, "OK26", Normal),
                ("SLS_0110", Jun01, Jun30, "OK26", Normal),
                ("SLS_0110", Jun15, Jun17, "OK26", Normal),
                ("SLS_0110", Jun15, Jun30, "OK26", Normal),
                ("SLS_0210", Jun01, Jun30, "OK26", Normal),
            },
            lines.Select(KeyOf).ToArray());
    }

    /// <summary>The rule name is carried (the corrected line's if there is one, else the current one) but not matched on.
    /// <b>Mutation:</b> add the rule to the key, or take the current line's rule first.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void RuleNameIsCarriedButNotMatchedOn()
    {
        Assert.Empty(CorrectionLineBuilder.Build(Emp, new[] { Line(7.4m, rule: "OLD") }, new[] { Line(7.4m, rule: "NEW") }));

        var changed = Assert.Single(CorrectionLineBuilder.Build(Emp, new[] { Line(7.4m, rule: "OLD") }, new[] { Line(8.4m, rule: "NEW") }));
        Assert.Equal("NEW", changed.SourceRuleId);
        var gone = Assert.Single(CorrectionLineBuilder.Build(Emp, new[] { Line(7.4m, rule: "OLD") }, []));
        Assert.Equal("OLD", gone.SourceRuleId);
    }

    // ── Paid-out flex (P-13b) ─────────────────────────────────────────────

    /// <summary>Two parts with paid-out flex: each line carries its own part's corrected hours, not the month's sum.
    /// <b>Mutation:</b> put the month's sum (10) on every flex line.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void FlexDelta_IsThePartsOwnCorrectedHours()
    {
        var lines = CorrectionLineBuilder.Build(
            Emp,
            new[] { Flex(3m, Jun01, Jun14), Flex(5m, Jun15, Jun30) },
            new[] { Flex(4m, Jun01, Jun14), Flex(6m, Jun15, Jun30) });

        Assert.Equal(new decimal?[] { 4m, 6m }, lines.Select(l => l.FlexDelta).ToArray());
    }

    /// <summary>A changed flex pay code: the old line says 0, the new one the hours.
    /// <b>Mutation:</b> put the old hours, or nothing, on the vanished key.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void FlexDelta_ChangedPayCode_OldIsZeroNewIsTheHours()
    {
        var lines = CorrectionLineBuilder.Build(
            Emp,
            new[] { Flex(3m, code: "SLS_0610") },
            new[] { Flex(3m, code: "SLS_0620") });

        Assert.Equal(
            new (string, decimal?)[] { ("SLS_0610", 0m), ("SLS_0620", 3m) },
            lines.Select(l => (l.WageType, l.FlexDelta)).ToArray());
    }

    /// <summary>A flex key that disappears says 0; a line that is not flex has none.
    /// <b>Mutations:</b> null on the vanished flex key; a delta on a normal-hours line.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void FlexDelta_VanishedKeyIsZero_NonFlexIsNull()
    {
        var lines = CorrectionLineBuilder.Build(
            Emp,
            new[] { Flex(3m, code: "SLS_0610"), Line(7.4m) },
            new[] { Line(8.4m) });

        Assert.Equal(
            new (string, decimal?)[] { ("SLS_0110", null), ("SLS_0610", 0m) },
            lines.Select(l => (l.WageType, l.FlexDelta)).ToArray());
    }

    // ── NetChangedHours ───────────────────────────────────────────────────

    /// <summary>Per pay code the size of the change in hours over the month, added up (the event's
    /// <c>TotalDifferenceHours</c>): a pure move is 0; a real 2 h is 2; +2 on one code and -2 on another is 4; -2 and +3 in
    /// two parts of one code is 1. <b>Mutations:</b> add each line's absolute difference; net across pay codes.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public void NetChangedHours_IsPerPayCodeOverTheMonth()
    {
        var twoParts = new[] { Line(74.00m, Jun01, Jun14), Line(88.80m, Jun15, Jun30) };

        Assert.Equal(0m, CorrectionLineBuilder.NetChangedHours(
            twoParts, new[] { Line(72.00m, Jun01, Jun14), Line(90.80m, Jun15, Jun30) }));
        Assert.Equal(2m, CorrectionLineBuilder.NetChangedHours(
            twoParts, new[] { Line(74.00m, Jun01, Jun14), Line(90.80m, Jun15, Jun30) }));
        Assert.Equal(1m, CorrectionLineBuilder.NetChangedHours(
            twoParts, new[] { Line(72.00m, Jun01, Jun14), Line(91.80m, Jun15, Jun30) }));
        Assert.Equal(4m, CorrectionLineBuilder.NetChangedHours(
            new[] { Line(10m), Line(10m, code: "SLS_0210") },
            new[] { Line(12m), Line(8m, code: "SLS_0210") }));
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static PayrollExportLine Line(
        decimal hours, DateOnly? start = null, DateOnly? end = null, string code = "SLS_0110",
        string ok = "OK26", string? type = Normal, string? rule = NormRule, decimal? amount = null) => new()
    {
        EmployeeId = Emp,
        WageType = code,
        Hours = hours,
        Amount = amount ?? hours * 200m,
        PeriodStart = start ?? Jun01,
        PeriodEnd = end ?? Jun30,
        OkVersion = ok,
        SourceRuleId = rule,
        SourceTimeType = type,
    };

    private static PayrollExportLine Flex(decimal hours, DateOnly? start = null, DateOnly? end = null, string code = "SLS_0610") =>
        Line(hours, start, end, code, type: FlexPayout, rule: FlexRule);

    private static IEnumerable<PayrollExportLine> Days(DateOnly start, DateOnly end, int count, decimal hours) =>
        Enumerable.Range(0, count).Select(_ => Line(hours, start, end));

    private static (string, DateOnly, DateOnly, string, string?, decimal, decimal, decimal) Shape(CorrectionExportLine l) =>
        (l.WageType, l.PeriodStart, l.PeriodEnd, l.OkVersion, l.SourceTimeType,
            l.OriginalHours, l.CorrectedHours, l.DifferenceHours);

    private static (string, DateOnly, DateOnly, string, string?) KeyOf(PayrollExportLine l) =>
        (l.WageType, l.PeriodStart, l.PeriodEnd, l.OkVersion, l.SourceTimeType);

    private static (string, DateOnly, DateOnly, string, string?) KeyOf(CorrectionExportLine l) =>
        (l.WageType, l.PeriodStart, l.PeriodEnd, l.OkVersion, l.SourceTimeType);
}
