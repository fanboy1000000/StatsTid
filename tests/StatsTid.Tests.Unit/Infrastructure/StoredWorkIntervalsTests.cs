using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;

namespace StatsTid.Tests.Unit.Infrastructure;

/// <summary>
/// S152 / TASK-15210 (w0.md ruling 19): <see cref="WorkTimeProjectionRepository.ReadIntervals"/>, the one reading of
/// a stored day's JSON. It never throws on a wrong shape: an element that is not an object with two texts, and a
/// value that is not a list, each give one period that <see cref="WorkClock"/> cannot read, and the readable
/// siblings are kept.
/// </summary>
[Trait("S152", "RED")]
public sealed class StoredWorkIntervalsTests
{
    private const string Good = """{"start":"08:00","end":"12:00"}""";

    /// <summary><b>Red conditions</b>: read the JSON as typed <c>WorkInterval</c> objects; every row but the null
    /// members throws while reading or in <c>WorkClock</c>.</summary>
    [Theory]
    [InlineData("""{"start":"13:00"}""")]
    [InlineData("""{"end":"13:00"}""")]
    [InlineData("""{"start":null,"end":"13:00"}""")]
    [InlineData("""{"start":"13:00","end":null}""")]
    [InlineData("""{"start":13,"end":"14:00"}""")]
    [InlineData("""{"start":["13:00"],"end":"14:00"}""")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("7")]
    [InlineData("\"13:00\"")]
    [InlineData("[]")]
    public void AnElementOfTheWrongShape_IsOneUnreadablePeriod_AndItsSiblingsCount(string bad)
    {
        var intervals = WorkTimeProjectionRepository.ReadIntervals($"[{Good},{bad},{Good}]");

        Assert.Equal(new[] { true, false, true }, intervals.Select(i => WorkClock.TryReadInterval(i.Start, i.End, out _)));
        Assert.Equal(8m, WorkClock.DayHours(intervals.Select(i => (i.Start, i.End))));
    }

    /// <summary><b>Red conditions</b>: read the JSON as a typed list; an object, a text and a number throw, and
    /// null gives a day with no period.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData(Good)]
    [InlineData("\"08:00-12:00\"")]
    [InlineData("7")]
    public void AValueThatIsNotAList_IsOneUnreadablePeriod(string json)
    {
        var interval = Assert.Single(WorkTimeProjectionRepository.ReadIntervals(json));

        Assert.False(WorkClock.TryReadInterval(interval.Start, interval.End, out _));
    }

    /// <summary>
    /// PostgreSQL stores JSON nested to thousands of levels, so no depth may stop the reading.
    ///
    /// <para><b>Red conditions</b>: parse with the default depth limit of 64; the parse throws.</para>
    /// </summary>
    [Theory]
    [InlineData(70)]
    [InlineData(10_000)]
    public void DeepNesting_IsOneUnreadablePeriod_AndItsSiblingCounts(int depth)
    {
        var nested = new string('[', depth) + new string(']', depth);

        var besideAGoodOne = WorkTimeProjectionRepository.ReadIntervals($"[{Good},{nested}]");
        var alone = WorkTimeProjectionRepository.ReadIntervals(nested);

        Assert.Equal(new[] { true, false }, besideAGoodOne.Select(i => WorkClock.TryReadInterval(i.Start, i.End, out _)));
        var only = Assert.Single(alone);
        Assert.False(WorkClock.TryReadInterval(only.Start, only.End, out _));
    }

    /// <summary><b>Red conditions</b> (mutation): replace every text by an empty one; the texts differ.</summary>
    [Fact]
    public void Texts_AreKeptAsStored_AndAnEmptyListIsAnEmptyDay()
    {
        var interval = Assert.Single(WorkTimeProjectionRepository.ReadIntervals("""[{"start":"ab:cd","end":"8:5"}]"""));

        Assert.Equal(("ab:cd", "8:5"), (interval.Start, interval.End));
        Assert.Empty(WorkTimeProjectionRepository.ReadIntervals("[]"));
    }
}
