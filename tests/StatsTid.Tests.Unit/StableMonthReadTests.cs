using StatsTid.Backend.Api.Services;

namespace StatsTid.Tests.Unit;

/// <summary>
/// S152 / TASK-15213-T, AC-41: the limit of three tries, and that no content leaves a month that keeps
/// changing, proved once on the shared helper (plan contract C2). One try is: read the stamp (what decides
/// what may be shown), ask whether it may be read, read the content, read the stamp again. The stamps are
/// handed out one by one from a list, so "three collisions" is exact and no timing is involved.
/// GATE: the helper is created by TASK-15213, so this file does not compile before it.
/// </summary>
public sealed class StableMonthReadTests
{
    private sealed class Script
    {
        private readonly Queue<string> _stamps;

        public Script(params string[] stamps) => _stamps = new Queue<string>(stamps);

        public int StampReads { get; private set; }
        public List<string> ContentReadFor { get; } = new();

        public Task<string> ReadStamp(CancellationToken ct)
        {
            StampReads++;
            return Task.FromResult(_stamps.Dequeue()); // throws if the helper reads more than scripted
        }

        public Task<string> ReadContent(string stamp, CancellationToken ct)
        {
            ContentReadFor.Add(stamp);
            return Task.FromResult($"content {ContentReadFor.Count}");
        }
    }

    /// <summary>Three tries, each with its own two stamps, none reused: six stamp reads, then
    /// <c>Changing</c> and no content.
    /// <para><b>Red conditions (mutations):</b> allow a fourth try (the queue runs out, or the counts are not
    /// 6 and 3); return the content with <c>Changing</c> (<c>Assert.Null</c> fails); reuse a try's second
    /// stamp as the next try's first (A B C D: stamp reads are not 6).</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task ThreeTriesThatEachSeeAChange_AreChanging_WithoutContent()
    {
        var script = new Script("A", "B", "B", "C", "C", "D");

        var result = await StableMonthRead.RunAsync<string, string>(
            script.ReadStamp, _ => true, script.ReadContent, CancellationToken.None);

        Assert.Equal("Changing", result.Outcome.ToString());
        Assert.Null(result.Content);
        Assert.Equal(6, script.StampReads);
        Assert.Equal(new[] { "A", "B", "C" }, script.ContentReadFor);
    }

    /// <summary>The first try collides, the second does not: the SECOND content is returned, with the stamp
    /// it was read under.
    /// <para><b>Red conditions (mutation):</b> return the first try's content.</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task ASecondTryThatHoldsStill_ReturnsItsOwnContent()
    {
        var script = new Script("A", "B", "B", "B");

        var result = await StableMonthRead.RunAsync<string, string>(
            script.ReadStamp, _ => true, script.ReadContent, CancellationToken.None);

        Assert.Equal("Read", result.Outcome.ToString());
        Assert.Equal("content 2", result.Content);
        Assert.Equal("B", result.Stamp);
        Assert.Equal(4, script.StampReads);
    }

    /// <summary>A stamp that may not be read: <c>NotAllowed</c>, and the content is never read.
    /// <para><b>Red conditions (mutation):</b> read the content before asking <c>mayRead</c>.</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task AStampThatMayNotBeRead_IsNotAllowed_AndNothingIsRead()
    {
        var script = new Script("DRAFT");

        var result = await StableMonthRead.RunAsync<string, string>(
            script.ReadStamp, stamp => stamp != "DRAFT", script.ReadContent, CancellationToken.None);

        Assert.Equal("NotAllowed", result.Outcome.ToString());
        Assert.Null(result.Content);
        Assert.Empty(script.ContentReadFor);
    }

    /// <summary>The month is taken back while it is being read: the second try's own stamp is asked again and
    /// refuses; the first try's content is dropped.
    /// <para><b>Red conditions (mutation):</b> ask <c>mayRead</c> on the first try only; the second content is
    /// returned as <c>Read</c>.</para></summary>
    [Fact]
    [Trait("S152", "GATE")]
    public async Task AMonthTakenBackBetweenTries_IsNotAllowed_WithoutContent()
    {
        var script = new Script("SENT", "DRAFT", "DRAFT", "DRAFT");

        var result = await StableMonthRead.RunAsync<string, string>(
            script.ReadStamp, stamp => stamp != "DRAFT", script.ReadContent, CancellationToken.None);

        Assert.Equal("NotAllowed", result.Outcome.ToString());
        Assert.Null(result.Content);
        Assert.Equal(new[] { "SENT" }, script.ContentReadFor);
    }
}
