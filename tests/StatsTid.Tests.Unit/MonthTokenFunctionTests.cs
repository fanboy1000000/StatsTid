using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit;

/// <summary>
/// S157 TASK-15704-T (GATE: <see cref="MonthContent"/> is created by the sprint). The token is SHA-256, lower-case hex,
/// of the text in PLAN-s157 contract K1. Each expected value here is the hash of that text written out by hand from the
/// contract's table: <c>v1</c>, the period line, then the entry, absence and work-time sections, each line ended by
/// <c>\n</c> and sorted ordinally within its section, numbers to four decimals away from zero and invariant. A wrong
/// line, field order, escaping, mark or number form changes the hash. REF criteria 21 and 22a (function rows).
/// </summary>
public sealed class MonthTokenFunctionTests
{
    private static readonly DateOnly Mon = new(2026, 5, 4);
    private static readonly DateOnly Tue = new(2026, 5, 5);
    private static readonly Guid PeriodId = new("0f8fad5b-d9cb-469f-a165-70867728950e");

    private static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private static TimeEntryProjectionRow Entry(
        DateOnly date, string? project, decimal hours, string? activity = "NORMAL", TimeOnly? start = null, long outboxId = 1) => new()
    {
        EventId = Guid.NewGuid(), EmployeeId = "e", Date = date, Hours = hours, TaskId = project, ActivityType = activity,
        StartTime = start, AgreementCode = "AC", OkVersion = "OK26", OccurredAt = DateTime.UtcNow, OutboxId = outboxId,
    };

    private static AbsenceProjectionRow Absence(DateOnly date, string type, decimal hours, decimal? days, long outboxId = 1) => new()
    {
        EventId = Guid.NewGuid(), EmployeeId = "e", Date = date, AbsenceType = type, Hours = hours, Feriedage = days,
        AgreementCode = "AC", OkVersion = "OK26", OccurredAt = DateTime.UtcNow, OutboxId = outboxId,
    };

    private static WorkTimeProjectionRow Work(DateOnly date, params (string Start, string End)[] periods) => new()
    {
        EmployeeId = "e", Date = date,
        Intervals = periods.Select(p => new WorkInterval { Start = p.Start, End = p.End }).ToList(),
    };

    private static ApprovalPeriod Period(string status = "DRAFT", long version = 3, Guid? id = null) => new()
    {
        PeriodId = id ?? PeriodId, EmployeeId = "e", OrgId = "o", PeriodStart = new DateOnly(2026, 5, 1),
        PeriodEnd = new DateOnly(2026, 5, 31), PeriodType = "MONTHLY", Status = status, Version = version,
        AgreementCode = "AC", OkVersion = "OK26",
    };

    private static string Token(
        TimeEntryProjectionRow[]? entries = null, AbsenceProjectionRow[]? absences = null,
        WorkTimeProjectionRow[]? work = null, ApprovalPeriod? period = null) =>
        MonthContent.From(entries ?? [], absences ?? [], work ?? [], period).Token();

    /// <summary>A month with nothing in it. Mutation: a section header, or a missing period written otherwise.</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void EmptyMonth_IsTheTwoFixedLines() =>
        Assert.Equal(Sha("v1\nP|-|-|0\n"), Token());

    /// <summary>Every section of K1, with rows given out of order: a project that needs escaping and the "=" mark, no
    /// project ("-", which sorts before "="), an absence with and without vacation days, two clock periods in stored
    /// order. Mutations: any field, order, escape or mark.</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void TheText_LineByLine()
    {
        var token = Token(
            entries: [Entry(Tue, "A B", 7.4m), Entry(Mon, "PRJ-1", 3.7m), Entry(Mon, null, 3.7m)],
            absences: [Absence(Tue, "SICK_DAY", 7.4m, null), Absence(Mon, "VACATION", 3.7m, 0.5m)],
            work: [Work(Tue, ("08:00", "15:24")), Work(Mon, ("11:30:00", "15:54"), ("08:00", "11:00"))],
            period: Period());

        Assert.Equal(Sha(
            "v1\n" +
            "P|0f8fad5b-d9cb-469f-a165-70867728950e|DRAFT|3\n" +
            "E|2026-05-04|-|3.7000\n" +
            "E|2026-05-04|=PRJ-1|3.7000\n" +
            "E|2026-05-05|=A%20B|7.4000\n" +
            "A|2026-05-04|=VACATION|3.7000|0.5000\n" +
            "A|2026-05-05|=SICK_DAY|7.4000|-\n" +
            "W|2026-05-04|11:30:00-15:54:00;08:00:00-11:00:00\n" +
            "W|2026-05-05|08:00:00-15:24:00\n"), token);
        Assert.Matches("^[0-9a-f]{64}$", token);
    }

    /// <summary>Two rows equal in every field stay two lines. Mutation: a set instead of a list.</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void EqualRows_AreBothKept() =>
        Assert.Equal(
            Sha("v1\nP|-|-|0\nE|2026-05-04|=PRJ-1|1.0000\nE|2026-05-04|=PRJ-1|1.0000\n"),
            Token(entries: [Entry(Mon, "PRJ-1", 1m), Entry(Mon, "PRJ-1", 1m)]));

    /// <summary>Rows of 0 hours and days without periods are left out. Mutation: they are written.</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void ZeroHoursAndEmptyDays_AreLeftOut() =>
        Assert.Equal(Token(), Token(
            entries: [Entry(Mon, "PRJ-1", 0m)], absences: [Absence(Mon, "VACATION", 0m, 0m)], work: [Work(Mon)]));

    /// <summary>7.4 and 7.4000 are one value. Mutation (M8): numbers written without a fixed form.</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void TrailingZeros_GiveOneToken()
    {
        Assert.Equal(
            Token(entries: [Entry(Mon, "PRJ-1", 7.4m)], absences: [Absence(Tue, "VACATION", 7.4m, 1m)]),
            Token(entries: [Entry(Mon, "PRJ-1", 7.4000m)], absences: [Absence(Tue, "VACATION", 7.4000m, 1.0000m)]));
    }

    /// <summary>Four decimals, a half away from zero (as the column stores): 7.12345 is 7.1235, 2.00005 is 2.0001.
    /// Mutation: banker's rounding (7.1234, 2.0000), or no rounding.</summary>
    [Theory]
    [Trait("S157", "GATE")]
    [InlineData("7.12345", "7.1235")]
    [InlineData("2.00005", "2.0001")]
    public void FourDecimals_AwayFromZero(string entered, string written)
    {
        var hours = decimal.Parse(entered, CultureInfo.InvariantCulture);
        Assert.Equal(
            Sha($"v1\nP|-|-|0\nE|2026-05-04|=PRJ-1|{written}\n"),
            Token(entries: [Entry(Mon, "PRJ-1", hours)]));
    }

    /// <summary>The text is invariant whatever the thread's culture. Mutation: a culture's decimal comma.</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void TheDanishCulture_ChangesNothing()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("da-DK");
            Assert.Equal(Sha("v1\nP|-|-|0\nE|2026-05-04|=PRJ-1|7.4000\n"), Token(entries: [Entry(Mon, "PRJ-1", 7.4m)]));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    /// <summary>"08:00" and "08:00:00" are one time. Mutation: the stored text written.</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void TheTwoFormsOfATime_GiveOneToken() =>
        Assert.Equal(
            Token(work: [Work(Mon, ("08:00", "15:00"))]),
            Token(work: [Work(Mon, ("08:00:00", "15:00:00"))]));

    /// <summary>A period that cannot be read is written as "?", its escaped start, "~" and its escaped end, stably.
    /// Mutation: it is dropped, or written as 0 or thrown on.</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void AnUnreadablePeriod_IsWrittenStably()
    {
        var row = Work(Mon, ("8 h", "x|y"));
        Assert.Equal(Sha("v1\nP|-|-|0\nW|2026-05-04|?8%20h~x%7Cy\n"), Token(work: [row]));
        Assert.Equal(Token(work: [row]), Token(work: [row]));
    }

    /// <summary>The fields K1 leaves out: an entry's activity type, start time and ids (ruling 34, and equal content
    /// gives an equal token). Mutation: any of them added to the text.</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void ActivityTypeTimesAndIds_AreNotInTheText() =>
        Assert.Equal(
            Token(entries: [Entry(Mon, "PRJ-1", 1m)]),
            Token(entries: [Entry(Mon, "PRJ-1", 1m, activity: "TRAVEL", start: new TimeOnly(9, 0), outboxId: 99)]));

    /// <summary>Each field of the model changes the token when it alone changes, a missing vacation-day figure and a
    /// 0 included, and a missing project and an empty one. Mutation: that field left out.</summary>
    [Theory]
    [Trait("S157", "GATE")]
    [InlineData("entry date")]
    [InlineData("entry project")]
    [InlineData("entry project none to empty")]
    [InlineData("entry hours")]
    [InlineData("absence date")]
    [InlineData("absence type")]
    [InlineData("absence hours")]
    [InlineData("vacation days")]
    [InlineData("vacation days none to 0")]
    [InlineData("work date")]
    [InlineData("work period")]
    [InlineData("work order")]
    [InlineData("month present")]
    [InlineData("month id")]
    [InlineData("month status")]
    [InlineData("month version")]
    public void EachField_ChangesTheToken(string field)
    {
        var (entry, absence, work, period) =
            (Entry(Mon, null, 1m), Absence(Mon, "VACATION", 7.4m, null),
             Work(Mon, ("08:00", "09:00"), ("10:00", "11:00")), (ApprovalPeriod?)Period());
        var before = Token([entry], [absence], [work], period);

        switch (field)
        {
            case "entry date": entry = Entry(Tue, null, 1m); break;
            case "entry project": entry = Entry(Mon, "PRJ-1", 1m); break;
            case "entry project none to empty": entry = Entry(Mon, "", 1m); break;
            case "entry hours": entry = Entry(Mon, null, 2m); break;
            case "absence date": absence = Absence(Tue, "VACATION", 7.4m, null); break;
            case "absence type": absence = Absence(Mon, "CARE_DAY", 7.4m, null); break;
            case "absence hours": absence = Absence(Mon, "VACATION", 3.7m, null); break;
            case "vacation days": absence = Absence(Mon, "VACATION", 7.4m, 1m); break;
            case "vacation days none to 0": absence = Absence(Mon, "VACATION", 7.4m, 0m); break;
            case "work date": work = Work(Tue, ("08:00", "09:00"), ("10:00", "11:00")); break;
            case "work period": work = Work(Mon, ("08:00", "09:01"), ("10:00", "11:00")); break;
            case "work order": work = Work(Mon, ("10:00", "11:00"), ("08:00", "09:00")); break;
            case "month present": period = null; break;
            case "month id": period = Period(id: Guid.NewGuid()); break;
            case "month status": period = Period(status: "REJECTED"); break;
            case "month version": period = Period(version: 4); break;
            default: throw new ArgumentOutOfRangeException(nameof(field));
        }

        Assert.NotEqual(before, Token([entry], [absence], [work], period));
    }
    /// <summary>"~" separates an unreadable period's two values, so a "~" inside a value is written %7E: a~b to c and a to
    /// b~c are two texts (ruling 82). Mutation: the "~" inside a value left as it is, which gives both "?a~b~c".</summary>
    [Fact]
    [Trait("S157", "GATE")]
    public void ATildeInsideAnUnreadableValue_DoesNotMoveTheBoundary()
    {
        var first = Token(work: [Work(Mon, ("a~b", "c"))]);
        var second = Token(work: [Work(Mon, ("a", "b~c"))]);

        Assert.Equal(Sha("v1\nP|-|-|0\nW|2026-05-04|?a%7Eb~c\n"), first);
        Assert.NotEqual(first, second);
    }

}
