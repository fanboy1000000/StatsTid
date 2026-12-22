using Microsoft.Extensions.Logging;
using StatsTid.Backend.Api.Services;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Validation;

/// <summary>
/// S152 / TASK-15210 (AC-7, REF "Clock times on the server"): an unreadable stored period counts 0 and is logged, and
/// the line holds no hours and nothing of the stored text. That each reader logs is
/// <c>Skema.WorkClockUnreadableLoggedTests</c> (Docker).
/// </summary>
[Trait("S152", "GATE")]
public sealed class WorkClockLoggingTests
{
    private static readonly DateOnly Day = new(2026, 6, 8);

    /// <summary>
    /// <b>Red conditions</b> (mutation): leave out the log call in <c>StoredDayHours</c> (no line), or write the stored
    /// text into the line (the exact message fails).
    /// </summary>
    [Fact]
    public void AnUnreadableStoredPeriod_CountsZero_AndIsLoggedWithoutItsText()
    {
        var logs = new ListLoggerFactory();

        var hours = WorkClock.StoredDayHours(logs, "emp-1", Day,
            [Interval("08:00", "15:24"), Interval("Anna Jensen", "12:00"), Interval("16:00 ", "17:00")]);

        Assert.Equal(7.4m, hours);
        var (level, message) = Assert.Single(logs.Lines);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Equal("The stored work time of emp-1 on 2026-06-08 holds 2 period(s) that cannot be read; they count as 0", message);
    }

    /// <summary><b>Red conditions</b> (mutation): log every stored day; the empty assertion fails.</summary>
    [Fact]
    public void AReadableStoredDay_IsNotLogged()
    {
        var logs = new ListLoggerFactory();

        Assert.Equal(7.4m, WorkClock.StoredDayHours(logs, "emp-1", Day, [Interval("08:00", "15:24")]));
        Assert.Empty(logs.Lines);
    }

    private static WorkInterval Interval(string start, string end) => new() { Start = start, End = end };

    private sealed class ListLoggerFactory : ILoggerFactory, ILogger
    {
        public List<(LogLevel Level, string Message)> Lines { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public void AddProvider(ILoggerProvider provider) { }
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add((logLevel, formatter(state, exception)));
    }
}
