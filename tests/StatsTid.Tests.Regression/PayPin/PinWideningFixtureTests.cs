using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Payroll;
using static StatsTid.Tests.Regression.Payroll.FlexRecordingWorld;

namespace StatsTid.Tests.Regression.PayPin;

/// <summary>
/// S150 / TASK-15081 (AC-4.3; r3.1 REF:240; ADR-043 D1, D2, D6; r3.1 S1-5 to S1-8, P-1, P-2) - the widened pay fixture:
/// five hand-built payroll months the demo data never produces, each payslip (the export lines) and each stored record
/// pinned to values worked out by hand from the rules, never from a run.
///
/// <para>
/// <b>In plain language.</b> PIN-1 (the demo-payslip pin) only sees what the six demo months produce: nobody there nears a
/// flex cap, leaves, or is sick on a worked day. These months cover what it cannot: flex above a cap is forfeited and the
/// next month opens from the capped closing, then a sick day is credited; a leaver whose balance is above a cap is cut to
/// the cap first and the leaving settles the rest; a leaver with a deficit has it recorded and never deducted; an
/// institution with no cap keeps a balance above the old central 100 h; and a month whose stored absence hours (saved
/// under a 37 h week) are worth more than the day now allows after a 35 h week is dated back, so payroll credits the day's
/// worth only and names what it cut (QUAL-284).
/// </para>
///
/// <para>
/// <b>What each fact asserts.</b> The calculation answer and the stored record, both against one hand-written
/// <see cref="Flex"/>; the exported lines (the multiset of source time type, hours and wage type, every line OK26 and every
/// amount equal to its hours: rate 1.0); the stored record's current lines, against the same multiset; the month's norm
/// on the answer's <c>NORM_CHECK_37H</c> row; the dated exit list; the clip list; and the <c>PayrollExportGenerated</c> event
/// as the record's mirror. No fact prints or reads the canonical PIN-1 text.
/// </para>
///
/// <para>
/// <b>Set-up order, in every fact.</b> The profile writer first, then the seeded ledger month, hours, absences and
/// approvals (a writer run after an approved month is in its reach may list that month for HR). Every person is HK, OK26,
/// fraction 1.0, on the flex scheme (no HR-facts row: unset membership counts as on), in an organisation of their own.
/// Absences are raw SQL rows: scenario 5's stored hours sit above the day's new worth, which the product would refuse
/// to save, so they exist only the way QUAL-284 describes them.
/// </para>
///
/// <para>
/// <b>Calendar (2026).</b> Ascension Thursday 14 May and Whit Monday 25 May are public holidays (<c>DanishCalendar</c>);
/// Grundlovsdag, 5 June, is not. OK26 began on 1 April 2026, so no month here crosses an OK-version change.
/// Docker-gated: <b>CI-pending</b>; the local PostgreSQL 16 cluster run is its binding local evidence.
/// </para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PinWideningFixtureTests : IClassFixture<FlexLedgerHostFixture>, IAsyncLifetime
{
    private static readonly DateOnly May = new(2026, 5, 1);
    private static readonly DateOnly Jun = new(2026, 6, 1);

    private const string Normal = "NORMAL_HOURS";
    private const string Sick = "SICK_DAY";
    private const string Vacation = "VACATION";

    // The wage-type table of docs/references/danish-agreements.md (SLS Codes): NORMAL_HOURS SLS_0110, SICK_DAY SLS_0540,
    // VACATION SLS_0510. Written here by hand, never read back from a run.
    private static readonly Dictionary<string, string> WageTypeOf = new(StringComparer.Ordinal)
    {
        [Normal] = "SLS_0110",
        [Sick] = "SLS_0540",
        [Vacation] = "SLS_0510",
    };

    // An outbox id sequence of this class only (no other class seeds from here).
    private static long _absenceOutboxSeq = 150_810_000;

    private readonly FlexLedgerHostFixture _fx;
    private FlexRecordingWorld _w = null!;

    public PinWideningFixtureTests(FlexLedgerHostFixture fx) => _fx = fx;

    public Task InitializeAsync()
    {
        _w = FlexRecordingWorld.Create(_fx);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _w.DisposeAsync();

    /// <summary>
    /// <b>R (CI); AC-4.3.</b> Two chained HK months: forfeiture, then a sick day. Profile: OK26 from Friday 1 May 2026,
    /// plus cap 10.00. May hours: 7.40 on every working day, 10.40 on Monday 4 to Thursday 7 May, Ascension and Whit Monday
    /// skipped. June hours: 7.40 on every weekday except Wednesday 10 June (no work; one <c>SICK_DAY</c> row of 7.40 by SQL)
    /// and Friday 19 June (5.40).
    /// <para>
    /// <b>May.</b> Norm: 21 weekdays less 2 holidays = 19 x 7.40 = 140.60. Worked 15 x 7.40 + 4 x 10.40 = 111.00 + 41.60 =
    /// 152.60. Delta +12.00; opening 0 (<c>LEDGER_START</c>). 12.00 &gt; cap 10.00: <c>FORFEITED</c>, removed 2.00, closing
    /// 10.00. Identity 0 + 12.00 - 2.00 - 0 + 0 = 10.00. Lines: 19 <c>NORMAL_HOURS</c> (15 x 7.40, 4 x 10.40).
    /// </para>
    /// <para>
    /// <b>June.</b> Norm: 22 weekdays = 162.80. Worked 20 x 7.40 + 5.40 = 153.40 (21 entries). Sick day: stored 7.40, worked 0,
    /// planned 7.40, credited min(7.40, 7.40 - 0) = 7.40, nothing clipped. Delta 153.40 + 7.40 - 162.80 = -2.00. Opening
    /// <c>CHAINED</c> 10.00 (May's capped closing, not its uncapped 12.00). 8.00 &lt;= 10.00: <c>WITHIN_CAP</c>, removed 0,
    /// closing 8.00. Identity 10.00 - 2.00 - 0 - 0 + 0 = 8.00. Lines: 21 <c>NORMAL_HOURS</c> (20 x 7.40, 1 x 5.40) and one
    /// <c>SICK_DAY</c> 7.40.
    /// </para>
    /// <para>
    /// <b>Red conditions (R: passes on master).</b> <c>15081/L-1</c>: the month-end cap test removes nothing, so May closes
    /// 12.00 (<c>WITHIN_CAP</c>, removed 0) and June opens 12.00 and closes 10.00. <c>15081/L-6</c>: the opening is not
    /// chained, so June opens 0 and closes -2.00 (<c>LEDGER_START</c>).
    /// </para>
    /// </summary>
    [Fact]
    public async Task ChainedHkMonths_MayForfeitsAboveTheCap_JuneChainsAndCreditsTheSickDay()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", new DateOnly(2026, 5, 1), new Dictionary<string, object?> { ["flexPlusCapHours"] = 10.00m });
        await _w.ApproveMonthAsync(p, May);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, May, new DateOnly(2026, 5, 31),
            new Dictionary<DateOnly, decimal>
            {
                [new DateOnly(2026, 5, 4)] = 10.40m, [new DateOnly(2026, 5, 5)] = 10.40m,
                [new DateOnly(2026, 5, 6)] = 10.40m, [new DateOnly(2026, 5, 7)] = 10.40m,
            },
            skip: new[] { new DateOnly(2026, 5, 14), new DateOnly(2026, 5, 25) });
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 6, 30),
            new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 19)] = 5.40m },
            skip: new[] { new DateOnly(2026, 6, 10) });
        await SeedAbsenceAsync(p, new DateOnly(2026, 6, 10), Sick, 7.40m);

        var may = Ok(await _w.ExportAsync(p, May), "May");
        var june = Ok(await _w.ExportAsync(p, Jun), "June");

        await AssertMonthAsync(p, May, may,
            new Flex(0m, 10.00m, "LEDGER_START", "FORFEITED", 2.00m, null, null, null, null, null, 0m, "2026-05-01..2026-06-01 ON"),
            Lines((Normal, 7.40m, 15), (Normal, 10.40m, 4)), 140.60m);
        await AssertMonthAsync(p, Jun, june,
            new Flex(10.00m, 8.00m, "CHAINED", "WITHIN_CAP", 0m, null, null, null, null, null, 0m, "2026-06-01..2026-07-01 ON"),
            Lines((Normal, 7.40m, 20), (Normal, 5.40m, 1), (Sick, 7.40m, 1)), 162.80m);
    }

    /// <summary>
    /// <b>R (CI); AC-4.3.</b> A leaver above a cap: employed until Wednesday 17 June 2026; profile OK26 from Monday 1 June,
    /// plus cap 10.00; May seeded as a prior ledger month closing 8.00; 7.40 on the 13 weekdays 1-17 June and 9.40 on Monday
    /// 8, Tuesday 9 and Wednesday 10 June.
    /// <para>
    /// <b>By hand.</b> Days that count: 1-17 June = 13 weekdays, no holiday; norm 13 x 7.40 = 96.20. Worked 10 x 7.40 + 3 x
    /// 9.40 = 74.00 + 28.20 = 102.20; delta +6.00. Opening <c>CHAINED</c> 8.00; balance at the exit 14.00. The order at an exit
    /// is settle, cap test, exit (r3.1 S1-6): the cap test removes 14.00 - 10.00 = 4.00 (<c>FORFEITED</c>), the exit
    /// (<c>LEAVER</c>, 17 June) forfeits the remaining 10.00, deficit 0, closing 0. Exit list (2026-06-17, LEAVER, +10.00),
    /// the balance after the stretch's cap test. No month-end cap test follows an exit: breach null; daily excess 0.
    /// Identity 8.00 + 6.00 - 4.00 - 10.00 + 0 = 0. Lines: 13 <c>NORMAL_HOURS</c> (10 x 7.40, 3 x 9.40).
    /// </para>
    /// <para>
    /// <b>Red conditions (R).</b> <c>15081/L-2</c>: the cap test before an exit is skipped, so the record shows removed 0 and
    /// forfeited 14.00 (the total lost is the same, the record's reason differs) and the exit list holds +14.00.
    /// </para>
    /// </summary>
    [Fact]
    public async Task LeaverAboveTheCap_CapTestThenExit_ClosesAtZero()
    {
        var p = await _w.NewPersonAsync(employmentEnd: new DateOnly(2026, 6, 17));
        await _w.SaveProfileAsync(p, "OK26", Jun, new Dictionary<string, object?> { ["flexPlusCapHours"] = 10.00m });
        // A ledger stub, not product history: only its closing (8.00) and state are real. It has empty lines, a placeholder hash
        // and no approval link, and it could not arise from the product (a month closing at that balance with no pay lines). It
        // exists only to give the measured month its opening.
        await _w.SeedLedgerMonthAsync(p, May, closing: 8m);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 6, 17), new Dictionary<DateOnly, decimal>
        {
            [new DateOnly(2026, 6, 8)] = 9.40m, [new DateOnly(2026, 6, 9)] = 9.40m, [new DateOnly(2026, 6, 10)] = 9.40m,
        });

        var june = Ok(await _w.ExportAsync(p, Jun), "June");

        await AssertMonthAsync(p, Jun, june,
            new Flex(8.00m, 0m, "CHAINED", "FORFEITED", 4.00m, "LEAVER", new DateOnly(2026, 6, 17), 10.00m, 0m, null, 0m,
                "2026-06-01..2026-07-01 ON"),
            Lines((Normal, 7.40m, 10), (Normal, 9.40m, 3)),
            96.20m,
            exits: new[] { ("2026-06-17", "LEAVER", 10.00m) });
    }

    /// <summary>
    /// <b>R (CI); AC-4.3.</b> A leaver with no cap, leaving with a deficit: employed until Friday 12 June 2026; no local
    /// profile at all; May seeded closing -3.00; 7.40 on the 10 weekdays 1-12 June, except 5.40 on Thursday 11 June and
    /// nothing on Wednesday 3 June, where one <c>SICK_DAY</c> row of 3.00 (below the day's room of 7.40) is stored by SQL.
    /// <para>
    /// <b>By hand.</b> Days that count: 1-12 June = 10 weekdays; norm 10 x 7.40 = 74.00. Worked 8 x 7.40 + 5.40 = 59.20 +
    /// 5.40 = 64.60 (9 entries). Sick day: stored 3.00, worked 0, planned 7.40, room 7.40, credited min(3.00, 7.40) = 3.00,
    /// nothing clipped. Delta 64.60 + 3.00 - 74.00 = -6.40. Opening <c>CHAINED</c> -3.00; balance at the exit -9.40. No plus
    /// cap: <c>NO_CAP_CONFIGURED</c>, removed 0. The exit (<c>LEAVER</c>, 12 June): forfeited 0, deficit 9.40, closing 0 -
    /// the deficit is recorded and never deducted. Exit list (2026-06-12, LEAVER, -9.40). Breach null; daily excess 0.
    /// Identity -3.00 - 6.40 - 0 - 0 + 9.40 = 0. Lines: 9 <c>NORMAL_HOURS</c> (8 x 7.40, 1 x 5.40) and <c>SICK_DAY</c> 3.00.
    /// </para>
    /// <para>
    /// <b>Red conditions (R).</b> <c>15081/L-3</c>: a negative balance at a leaver's exit is left unsettled (no exit for a
    /// deficit), so the month closes -9.40 with no exit kind, date or deficit and an empty exit list. <c>15081/L-8</c>: a
    /// row is granted the day's room, not its stored hours, so the sick day credits 7.40 (delta -2.00) and the deficit reads 5.00.
    /// </para>
    /// </summary>
    [Fact]
    public async Task LeaverWithNoCap_NegativeBalance_DeficitRecordedNotDeducted()
    {
        var p = await _w.NewPersonAsync(employmentEnd: new DateOnly(2026, 6, 12));
        // A ledger stub, not product history: only its closing (-3.00) and state are real. It has empty lines, a placeholder hash
        // and no approval link, and it could not arise from the product (a month closing at that balance with no pay lines). It
        // exists only to give the measured month its opening.
        await _w.SeedLedgerMonthAsync(p, May, closing: -3m);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 6, 12), new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 11)] = 5.40m },
            skip: new[] { new DateOnly(2026, 6, 3) });
        await SeedAbsenceAsync(p, new DateOnly(2026, 6, 3), Sick, 3.00m);

        var june = Ok(await _w.ExportAsync(p, Jun), "June");

        await AssertMonthAsync(p, Jun, june,
            new Flex(-3.00m, 0m, "CHAINED", "NO_CAP_CONFIGURED", 0m, "LEAVER", new DateOnly(2026, 6, 12), 0m, 9.40m, null, 0m,
                "2026-06-01..2026-07-01 ON"),
            Lines((Normal, 7.40m, 8), (Normal, 5.40m, 1), (Sick, 3.00m, 1)),
            74.00m,
            exits: new[] { ("2026-06-12", "LEAVER", -9.40m) });
    }

    /// <summary>
    /// <b>R (CI); AC-4.3.</b> An institution with no cap, above the retired central HK cap of 100 h (ADR-043 D6: never sourced,
    /// seeded null). Two rows, each its own person: (a) no local profile at all; (b) a profile saved through the writer for
    /// OK26 from Friday 1 May 2026 with no flex setting (the shape of AC-2.2's April). May seeded closing 98.00; 7.40 on
    /// every June weekday and 12.40 on Tuesday 2 June.
    /// <para>
    /// <b>By hand.</b> Norm 22 x 7.40 = 162.80. Worked 21 x 7.40 + 12.40 = 155.40 + 12.40 = 167.80; delta +5.00. Opening
    /// <c>CHAINED</c> 98.00; <c>NO_CAP_CONFIGURED</c>, removed 0, closing 103.00 (above 100). Breach null; daily excess 0; no
    /// exit. Identity 98.00 + 5.00 - 0 - 0 + 0 = 103.00. Lines: 22 <c>NORMAL_HOURS</c> (21 x 7.40, 1 x 12.40).
    /// </para>
    /// <para>
    /// <b>Red conditions (R).</b> <c>15081/L-4</c>: a missing plus cap falls back to 100 h, so June shows <c>FORFEITED</c>,
    /// removed 3.00, closing 100.00.
    /// </para>
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InstitutionWithNoCap_AboveTheRetiredCentralCap_NothingForfeited(bool profileSavedWithNoFlexSetting)
    {
        var p = await _w.NewPersonAsync();
        if (profileSavedWithNoFlexSetting)
            await _w.SaveProfileAsync(p, "OK26", new DateOnly(2026, 5, 1)); // the writer first: May is about to be a seeded month
        // A ledger stub, not product history: only its closing (+98.00) and state are real. It has empty lines, a placeholder hash
        // and no approval link, and it could not arise from the product (a month closing at that balance with no pay lines). It
        // exists only to give the measured month its opening.
        await _w.SeedLedgerMonthAsync(p, May, closing: 98m);
        await _w.ApproveMonthAsync(p, Jun);
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 6, 30), new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 6, 2)] = 12.40m });

        var june = Ok(await _w.ExportAsync(p, Jun), "June");

        await AssertMonthAsync(p, Jun, june,
            new Flex(98.00m, 103.00m, "CHAINED", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-06-01..2026-07-01 ON"),
            Lines((Normal, 7.40m, 21), (Normal, 12.40m, 1)), 162.80m);
    }

    /// <summary>
    /// <b>R (CI); AC-4.3.</b> The QUAL-284 month (quality register): stored absence hours saved under a 37 h week are worth
    /// more than the day allows once a 35 h week is dated back. Inputs in this order: the profile writer, OK26 from Monday
    /// 1 June 2026 (a weekly norm is dated a Monday), <c>weeklyNormHours</c> 35.0, no flex cap; then by SQL 7.00 on every
    /// June weekday except Monday 8 June (no work), Tuesday 9 June (3.00) and Wednesday 10 June (no work);
    /// <c>SICK_DAY</c> 7.40 on 8 June; <c>SICK_DAY</c> 4.40 on 9 June (the 37 h day less the 3.00 worked); <c>VACATION</c> 7.40
    /// on 10 June (the type the registered defect reached); June approved.
    /// <para>
    /// <b>By hand.</b> Planned = round(35 x 1.0 / 5, 2) = 7.00 a day; norm 22 x 7.00 = 154.00. Worked 19 x 7.00 + 3.00 =
    /// 136.00 (20 entries). Credited: 8 June min(7.40, 7.00 - 0) = 7.00; 9 June min(4.40, 7.00 - 3.00) = 4.00; 10 June
    /// min(7.40, 7.00 - 0) = 7.00; total 18.00. Clip list: (2026-06-08, SICK_DAY, 7.40, 7.00), (2026-06-09, SICK_DAY, 4.40,
    /// 4.00), (2026-06-10, VACATION, 7.40, 7.00). Delta 136.00 + 18.00 - 154.00 = 0.00; opening 0 (<c>LEDGER_START</c>);
    /// <c>NO_CAP_CONFIGURED</c>, removed 0, closing 0.00. Identity 0 + 0 - 0 - 0 + 0 = 0. Lines: 20 <c>NORMAL_HOURS</c> (19 x
    /// 7.00, 1 x 3.00), <c>SICK_DAY</c> 7.00, <c>SICK_DAY</c> 4.00, <c>VACATION</c> 7.00.
    /// </para>
    /// <para>
    /// <b>Red conditions (R).</b> <c>15081/L-5</c>: the allocation grants each row its stored hours (the min against the
    /// day's room dropped): credits 7.40, 4.40 and 7.40 = 19.20, closing +1.20, an empty clip list. Ignoring the profile's
    /// weekly norm (37 h) would give norm 162.80, credits 19.20 and closing -7.60.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Qual284Month_StoredAbsenceHoursAboveTheDay_CreditedTheDayOnly()
    {
        var p = await _w.NewPersonAsync();
        await _w.SaveProfileAsync(p, "OK26", Jun, new Dictionary<string, object?> { ["weeklyNormHours"] = 35.0m });
        var hours = new Dictionary<DateOnly, decimal>();
        for (var d = Jun; d.Month == 6; d = d.AddDays(1))
            hours[d] = 7.00m;
        hours[new DateOnly(2026, 6, 9)] = 3.00m;
        await _w.SeedWeekdaysAsync(p, Jun, new DateOnly(2026, 6, 30), hours, skip: new[] { new DateOnly(2026, 6, 8), new DateOnly(2026, 6, 10) });
        await SeedAbsenceAsync(p, new DateOnly(2026, 6, 8), Sick, 7.40m);
        await SeedAbsenceAsync(p, new DateOnly(2026, 6, 9), Sick, 4.40m);
        await SeedAbsenceAsync(p, new DateOnly(2026, 6, 10), Vacation, 7.40m);
        await _w.ApproveMonthAsync(p, Jun);

        var june = Ok(await _w.ExportAsync(p, Jun), "June");

        await AssertMonthAsync(p, Jun, june,
            new Flex(0m, 0.00m, "LEDGER_START", "NO_CAP_CONFIGURED", 0m, null, null, null, null, null, 0m, "2026-06-01..2026-07-01 ON"),
            Lines((Normal, 7.00m, 19), (Normal, 3.00m, 1), (Sick, 7.00m, 1), (Sick, 4.00m, 1), (Vacation, 7.00m, 1)),
            154.00m,
            clipped: new[]
            {
                (new DateOnly(2026, 6, 8), Sick, 7.40m, 7.00m),
                (new DateOnly(2026, 6, 9), Sick, 4.40m, 4.00m),
                (new DateOnly(2026, 6, 10), Vacation, 7.40m, 7.00m),
            });
    }

    // ═════════════════════════════════════════════════════════════════════
    // Helpers (private: FlexRecordingWorld is shared and not edited here)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>One stored absence row by SQL: HK, OK26, <c>feriedage</c> NULL (these types draw on no recorded quota use here).</summary>
    private Task SeedAbsenceAsync(Person person, DateOnly day, string absenceType, decimal hours) =>
        _w.ExecAsync(
            """
            INSERT INTO absences_projection
                (event_id, employee_id, date, absence_type, hours, feriedage, agreement_code, ok_version, occurred_at, outbox_id)
            VALUES
                (gen_random_uuid(), @emp, @date, @type, @hours, NULL, 'HK', 'OK26', NOW(), @outbox)
            """,
            ("emp", person.EmployeeId), ("date", day), ("type", absenceType), ("hours", hours),
            ("outbox", Interlocked.Increment(ref _absenceOutboxSeq)));

    /// <summary>The expected lines, one entry per line: (time type, hours, wage type), in a fixed order.</summary>
    private static IReadOnlyList<(string Type, decimal Hours, string Wage)> Lines(params (string Type, decimal Hours, int Count)[] groups) =>
        Sorted(groups.SelectMany(g => Enumerable.Repeat((g.Type, g.Hours, WageTypeOf[g.Type]), g.Count)));

    private static IReadOnlyList<(string Type, decimal Hours, string Wage)> Sorted(IEnumerable<(string Type, decimal Hours, string Wage)> lines) =>
        lines.OrderBy(l => l.Type, StringComparer.Ordinal).ThenBy(l => l.Hours).ToList();

    /// <summary>
    /// One exported month, field by field: the calculation answer and the stored record against <paramref name="expected"/>;
    /// the exit list (answer and event) and the clip list against theirs (empty when none is given); the lines'
    /// multiset, OK version and amounts; the stored record's lines against the same multiset; the month's norm; and the
    /// export event as the record's mirror.
    /// </summary>
    private async Task AssertMonthAsync(
        Person person, DateOnly month, PeriodCalculationResult result, Flex expected,
        IReadOnlyList<(string Type, decimal Hours, string Wage)> lines,
        decimal norm,
        IReadOnlyList<(string Date, string Kind, decimal Balance)>? exits = null,
        IReadOnlyList<(DateOnly Date, string Type, decimal Stored, decimal Credited)>? clipped = null)
    {
        var record = await _w.RequireRecordAsync(person, month);
        var evt = await _w.ExportEventAsync(person, month);
        var expectedExits = exits ?? Array.Empty<(string, string, decimal)>();
        var expectedClipped = clipped ?? Array.Empty<(DateOnly, string, decimal, decimal)>();
        Assert.Multiple(
            () => Assert.Equal(expected, Of(result)),
            () => Assert.Equal(expected, Of(record)),
            () => Assert.Equal(expectedExits, Exits(result)),
            () => Assert.Equal(expectedExits, Exits(evt)),
            () => Assert.Equal(
                expectedClipped,
                (result.ClippedAbsences ?? Array.Empty<ClippedAbsence>()).Select(c => (c.Date, c.AbsenceType, c.Stored, c.Credited)).ToList()),
            () => Assert.Equal(lines, Sorted(result.ExportLines.Select(l => (l.SourceTimeType ?? "(none)", l.Hours, l.WageType)))),
            () => Assert.All(result.ExportLines, l => Assert.Equal("OK26", l.OkVersion)),
            () => Assert.All(result.ExportLines, l => Assert.Equal(l.Hours, l.Amount)),
            // The stored record's lines are the same hand multiset (the diff baseline a recalculation reads).
            () => Assert.Equal(lines, Sorted(record.CurrentLines.Select(l => (l.SourceTimeType ?? "(none)", l.Hours, l.WageType)))),
            // The month's norm, the one NORM_CHECK_37H row that carries the figure (the record stores no norm).
            () => Assert.Equal(
                norm,
                result.RuleResults.Single(r => r.RuleId == "NORM_CHECK_37H" && r.NormHoursTotal is not null).NormHoursTotal));
        AssertMirrors(record, evt);
    }
}
