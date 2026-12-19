using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Segmentation;

/// <summary>
/// S150 TASK-15010-T (ruling R-D11; r3.1 P-12; ADR-043 D9) - which customary day counts on a day.
///
/// <para>
/// <b>Plain language.</b> An institution can have several customary days that fall on the same date: one for
/// everyone ("all") or for one agreement, and one tied to a single date or repeating every year. Exactly one may
/// count on a day. The rule: a custom scoped to the employee's agreement beats one for "all", and then a single date
/// beats a yearly repeat. So of the four forms, the order is: agreement and single date, agreement and yearly,
/// "all" and single date, "all" and yearly. A custom that is voided, not yet in force, ended, for another agreement
/// or for another date does not count at all.
/// </para>
///
/// <para>
/// <b>Kind N</b> (names <see cref="CustomaryDayPrecedence"/>, which TASK-15010 creates). Red conditions, by named
/// mutation at the wave gate (15010-T/L-4: the two rank weights swapped, so a single date beats the agreement scope):
/// the pairing "agreement and yearly" against "all and single date" and the every-subset fact fail on the wrong winner
/// (the other pairings still pass, since one weight alone decides them). Expected values are
/// P-12's order, not a run of the code.
/// </para>
/// </summary>
public sealed class CustomaryDayPrecedenceTests
{
    // Thursday 24 December 2026: the day every candidate below is about.
    private static readonly DateOnly Day = new(2026, 12, 24);

    private static CustomaryDay Make(
        string? agreement, bool single,
        DateOnly? validFrom = null, DateOnly? validTo = null, bool voided = false,
        DateOnly? singleDate = null, int month = 12, int dayOfMonth = 24) =>
        new(agreement,
            single ? singleDate ?? Day : null,
            single ? null : month,
            single ? null : dayOfMonth,
            "PAID_DAY_OFF", "WHOLE_DAY", null, null, "GIVEN_TO_ALL",
            validFrom ?? new DateOnly(2026, 1, 1), validTo, voided);

    // The four forms, best first (P-12): agreement-scoped before "all", then a single date before a yearly repeat.
    private static CustomaryDay[] Four() =>
    [
        Make("HK", single: true),
        Make("HK", single: false),
        Make(null, single: true),
        Make(null, single: false),
    ];

    private static IEnumerable<int[]> Permutations(int[] items)
    {
        if (items.Length <= 1) { yield return items; yield break; }
        for (var i = 0; i < items.Length; i++)
            foreach (var rest in Permutations(items.Where((_, j) => j != i).ToArray()))
                yield return [items[i], .. rest];
    }

    [Fact]
    public void NoCandidates_GivesNone() =>
        Assert.Null(CustomaryDayPrecedence.Select([], "HK", Day));

    [Theory]
    [InlineData(0, 1)] // agreement and single date beats agreement and yearly
    [InlineData(0, 2)] // ... beats "all" and single date
    [InlineData(0, 3)] // ... beats "all" and yearly
    [InlineData(1, 2)] // agreement and yearly beats "all" and single date (scope before date form)
    [InlineData(1, 3)] // ... beats "all" and yearly
    [InlineData(2, 3)] // "all" and single date beats "all" and yearly
    public void EveryPairing_TheHigherFormWins_InEitherInputOrder(int better, int worse)
    {
        var four = Four();
        Assert.Same(four[better], CustomaryDayPrecedence.Select([four[better], four[worse]], "HK", Day));
        Assert.Same(four[better], CustomaryDayPrecedence.Select([four[worse], four[better]], "HK", Day));
    }

    [Fact]
    public void EverySubsetInEveryOrder_TheBestFormPresentWins()
    {
        var four = Four();
        for (var mask = 1; mask < 16; mask++)
        {
            var present = Enumerable.Range(0, 4).Where(i => (mask & (1 << i)) != 0).ToArray();
            foreach (var order in Permutations(present))
            {
                var picked = CustomaryDayPrecedence.Select(order.Select(i => four[i]).ToList(), "HK", Day);
                Assert.Same(four[present.Min()], picked);
            }
        }
    }

    [Fact]
    public void ACandidateThatDoesNotApply_IsSkipped_AndTheNextBestCounts()
    {
        var yearlyAll = Make(null, single: false);

        // Voided.
        Assert.Same(yearlyAll,
            CustomaryDayPrecedence.Select([Make("HK", true, voided: true), yearlyAll], "HK", Day));
        // Scoped to another agreement.
        Assert.Same(yearlyAll,
            CustomaryDayPrecedence.Select([Make("AC", true), yearlyAll], "HK", Day));
        // Not yet in force: valid from the day after.
        Assert.Same(yearlyAll,
            CustomaryDayPrecedence.Select([Make("HK", true, validFrom: Day.AddDays(1)), yearlyAll], "HK", Day));
        // Ended: valid to is end-exclusive, so valid to the day itself is already over.
        Assert.Same(yearlyAll,
            CustomaryDayPrecedence.Select([Make("HK", true, validTo: Day), yearlyAll], "HK", Day));
        // A single date for another day.
        Assert.Same(yearlyAll,
            CustomaryDayPrecedence.Select([Make("HK", true, singleDate: Day.AddDays(-1)), yearlyAll], "HK", Day));
        // A yearly repeat for another month, or another day of the month.
        Assert.Same(yearlyAll,
            CustomaryDayPrecedence.Select([Make("HK", false, month: 11), yearlyAll], "HK", Day));
        Assert.Same(yearlyAll,
            CustomaryDayPrecedence.Select([Make("HK", false, dayOfMonth: 25), yearlyAll], "HK", Day));
    }

    [Fact]
    public void NoCandidateApplies_GivesNone()
    {
        var none = new[]
        {
            Make("HK", true, voided: true),
            Make("AC", true),
            Make("HK", true, validFrom: Day.AddDays(1)),
            Make("HK", false, validTo: Day),
            Make(null, true, singleDate: Day.AddDays(7)),
            Make(null, false, month: 6, dayOfMonth: 5),
        };
        Assert.Null(CustomaryDayPrecedence.Select(none, "HK", Day));
    }

    [Fact]
    public void TheFirstAndLastDayInForce_Count()
    {
        // Valid from the day itself counts (start inclusive); valid to the day after counts (end exclusive).
        var edge = Make("HK", true, validFrom: Day, validTo: Day.AddDays(1));
        Assert.Same(edge, CustomaryDayPrecedence.Select([edge], "HK", Day));
    }
}
