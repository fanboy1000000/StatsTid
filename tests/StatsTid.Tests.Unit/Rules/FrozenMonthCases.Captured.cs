using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// The months that are only captured, and the list of all the frozen months. Adding, changing or
/// removing a month means capturing again (<see cref="FrozenMonthTests"/>).
/// </summary>
internal static partial class FrozenMonthCases
{
    public static IReadOnlyList<FrozenMonthCase> All() =>
    [
        PlainHkJune2025(),
        PartTimeHolidayMay2026(),
        CustomaryDayJune2026(),
        ReducedAbsenceSeptember2026(),
        DailyCapAndCapPaidOutSeptember2026(),
        CapExceptionSeptember2026(),
        LeaverSeptember2026(),
        LeaveAndReenterFlexSeptember2026(),
        EasterApril2026(),
        ChristmasCustomaryHoursDecember2026(),
        OfficeHoursAndCustomFromTime(),
        FractionChangeMidMonth(),
        LeaverOwingHours(),
        CapForfeited(),
        MinusCapBreached(),
        AbsenceOrderOnCrowdedDays(),
        OnCallMonth(),
        AnnualNormResearcher(),
        EasterMarch2027(),
        LeavesSchemeAtPeriodEnd(),
        PartTime0625HalfEvenSeptember2026(),
        LeaverWithCapAndExceptionSeptember2026(),
        StartsMidMonthSeptember2026(),
        CustomsAndRoundingJanuary2027(),
        OffFlexWholeMonth(),
    ];

    // Skaertorsdag 2, Langfredag 3, 2. Paaskedag 6 April; work on the 3rd, a sick day the 7th.
    private static FrozenMonthCase EasterApril2026() => Month(
        "09-easter-april-2026", 2026, 4,
        [Piece(D(2026, 4, 1), D(2026, 4, 30), Config("HK", D(2026, 4, 1)))],
        Work(2026, 4, 7.75m, 1, 3, 8, 9, 10, 13, 14, 15, 16, 17, 20, 21, 22, 23, 24, 27, 28, 29, 30),
        opening: 3.35m,
        absences: [Absent(D(2026, 4, 7), AbsenceTypes.SickDay, 7.4m)]);

    // 30 hours (0.811) until 15 September, half time from the 16th.
    private static FrozenMonthCase FractionChangeMidMonth()
    {
        var config = Config("HK", D(2026, 9, 1));
        return Month(
            "12-fraction-change-mid-month-september-2026", 2026, 9,
            [
                Piece(D(2026, 9, 1), D(2026, 9, 15), config, 0.811m),
                Piece(D(2026, 9, 16), D(2026, 9, 30), config, 0.5m),
            ],
            Work(2026, 9, 5.25m, Sep26Weekdays.Except([17]).ToArray()),
            opening: -2.17m,
            absences: [Absent(D(2026, 9, 17), AbsenceTypes.Vacation, 0m)]);
    }

    private static FrozenMonthCase LeaverOwingHours() => Month(
        "13-leaver-owing-hours-october-2026", 2026, 10,
        [Piece(D(2026, 10, 1), D(2026, 10, 31), Config("HK", D(2026, 10, 1), minusCap: 1m))],
        Work(2026, 10, 6.10m, 1, 2, 5, 6, 7, 8, 9, 12, 13, 14, 15, 16),
        opening: -4.00m,
        cutoff: D(2026, 10, 16));

    private static FrozenMonthCase CapForfeited() => Month(
        "14-cap-forfeited-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30), Config("PROSA", D(2026, 9, 1), plusCap: 37m, aboveCap: "FORFEIT"))],
        Work(2026, 9, 8.33m, Sep26Weekdays),
        opening: 29.50m);

    private static FrozenMonthCase MinusCapBreached() => Month(
        "15-minus-cap-breached-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30), Config("HK", D(2026, 9, 1), plusCap: 37m, minusCap: 10m))],
        Work(2026, 9, 6.50m, Sep26Weekdays),
        opening: -3.00m);

    // Days holding more absence than fits: the order of DayAllocation decides what counts. The last two
    // pieces raise the week to 40 h, so a whole-day code is worth more than it was stored at.
    private static FrozenMonthCase AbsenceOrderOnCrowdedDays() => Month(
        "16-absence-order-on-crowded-days-september-2026", 2026, 9,
        [
            Piece(D(2026, 9, 1), D(2026, 9, 20), Config("HK", D(2026, 9, 1))),
            Piece(D(2026, 9, 21), D(2026, 9, 30), Config("HK", D(2026, 9, 21), weekly: 40m)),
        ],
        [
            .. Work(2026, 9, 7.40m, 4, 10, 11, 14, 15, 16, 17, 18, 23, 24, 25, 28, 29, 30),
            .. Work(2026, 9, 5.40m, 9),
        ],
        absences:
        [
            Absent(D(2026, 9, 1), AbsenceTypes.Vacation, 7.4m),
            Absent(D(2026, 9, 1), AbsenceTypes.ChildSick1, 5.0m),
            Absent(D(2026, 9, 2), AbsenceTypes.LeaveWithoutPay, 7.4m),
            Absent(D(2026, 9, 2), AbsenceTypes.ParentalLeave, 4.0m),
            Absent(D(2026, 9, 3), AbsenceTypes.SpecialHolidayAllowance, 3.0m),
            Absent(D(2026, 9, 3), AbsenceTypes.Vacation, 6.0m),
            Absent(D(2026, 9, 7), AbsenceTypes.ChildSick2, 7.4m),
            Absent(D(2026, 9, 8), AbsenceTypes.ChildSick3, 0m),
            Absent(D(2026, 9, 9), AbsenceTypes.ChildSickCallHome, 2.0m),
            Absent(D(2026, 9, 21), AbsenceTypes.CareDay, 7.4m),
            Absent(D(2026, 9, 22), AbsenceTypes.SeniorDay, 7.4m),
            Absent(D(2026, 9, 23), AbsenceTypes.LeaveWithPay, 2.5m),
        ]);

    // Records today's behaviour, not the rule: an on-call hour is paid at the on-call rate and also counted
    // as worked (QUAL-232).
    private static FrozenMonthCase OnCallMonth() => Month(
        "17-on-call-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30), Config("HK", D(2026, 9, 1)))],
        [
            .. Work(2026, 9, 7.40m, Sep26Weekdays),
            Entry(D(2026, 9, 5), 6.00m, "ON_CALL"),
            Entry(D(2026, 9, 16), 3.50m, "ON_CALL"),
        ]);

    private static FrozenMonthCase AnnualNormResearcher() => Month(
        "18-annual-norm-researcher-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30),
            Config("AC_RESEARCH", D(2026, 9, 1), normModel: NormModel.ANNUAL_ACTIVITY), 0.811m)],
        Work(2026, 9, 7.00m, Sep26Weekdays),
        opening: 1.11m);

    // 25, 26 and 29 March 2027 are holidays.
    private static FrozenMonthCase EasterMarch2027() => Month(
        "19-easter-march-2027", 2027, 3,
        [Piece(D(2027, 3, 1), D(2027, 3, 31), Config("HK", D(2027, 3, 1)), 0.811m)],
        Work(2027, 3, 6.00m, 1, 2, 3, 4, 5, 8, 9, 10, 11, 12, 15, 16, 17, 18, 19, 22, 23, 24, 30, 31));

    private static FrozenMonthCase LeavesSchemeAtPeriodEnd() => Month(
        "20-leaves-flex-on-the-last-day-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30), Config("HK", D(2026, 9, 1)))],
        Work(2026, 9, 7.00m, Sep26Weekdays),
        opening: 2.00m,
        onFlexDayAfter: false);

    // 40 h week (a day is 8.00). 1 January is worked. 4 January: vacation booked on a paid customary day.
    // 5 January: closure day. 6 January: on-request custom. 7 January: a 0-hour sick day. 8 January:
    // hours with three decimals beside a vacation day. It records today's behaviour for the 0-hour row: it
    // counts 7.40 (the 37 h basis), not the day's 8.00.
    private static FrozenMonthCase CustomsAndRoundingJanuary2027() => Month(
        "24-customs-and-rounding-january-2027", 2027, 1,
        [Piece(D(2027, 1, 1), D(2027, 1, 31), Config("HK", D(2027, 1, 1), weekly: 40m))],
        [
            .. Work(2027, 1, 2.00m, 1),
            .. Work(2027, 1, 3.125m, 8),
            .. Work(2027, 1, 8.00m, 11, 12, 13, 14, 15, 18, 19, 20, 21, 22, 25, 26, 27, 28, 29),
        ],
        absences:
        [
            Absent(D(2027, 1, 4), AbsenceTypes.Vacation, 8.0m),
            Absent(D(2027, 1, 7), AbsenceTypes.SickDay, 0m),
            Absent(D(2027, 1, 8), AbsenceTypes.Vacation, 8.0m),
        ],
        customs:
        [
            PaidDayOff(D(2027, 1, 4)),
            new(D(2027, 1, 5), "CLOSURE_DAY", "WHOLE_DAY", null, null, null),
            new(D(2027, 1, 6), "PAID_DAY_OFF", "WHOLE_DAY", null, null, "ON_REQUEST"),
        ]);

    private static FrozenMonthCase OffFlexWholeMonth() => Month(
        "25-off-flex-the-whole-month-october-2026", 2026, 10,
        [Piece(D(2026, 10, 1), D(2026, 10, 31), Config("HK", D(2026, 10, 1)), onFlex: false)],
        Work(2026, 10, 8.00m, 1, 2, 5, 6, 7, 8, 9),
        opening: 4.25m,
        absences: [Absent(D(2026, 10, 12), AbsenceTypes.Vacation, 7.4m)]);
}
