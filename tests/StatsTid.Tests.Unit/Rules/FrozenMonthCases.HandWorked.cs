using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// The months that are also worked out by hand (<see cref="FrozenMonthHandWorkedTests"/> holds the
/// working). Weekday lists are written out so the working can be followed day by day.
/// </summary>
internal static partial class FrozenMonthCases
{
    public static FrozenMonthCase PlainHkJune2025() => Month(
        "01-plain-hk-june-2025", 2025, 6,
        [Piece(D(2025, 6, 1), D(2025, 6, 30), Config("HK", D(2025, 6, 1)))],
        [
            .. Work(2025, 6, 7.40m, 2, 3, 4, 5, 6, 11, 12, 13, 16, 17, 18, 19, 20, 23, 24, 25, 26, 27, 30),
            .. Work(2025, 6, 13.40m, 10),
        ]);

    public static FrozenMonthCase PartTimeHolidayMay2026() => Month(
        "02-part-time-0811-holiday-month-may-2026", 2026, 5,
        [Piece(D(2026, 5, 1), D(2026, 5, 31), Config("HK", D(2026, 5, 1)), 0.811m)],
        [
            .. Work(2026, 5, 6.00m, 1, 5, 6, 7, 8, 11, 12, 13, 15, 18, 19, 20, 21, 22, 26, 27, 28, 29),
            .. Work(2026, 5, 4.00m, 14),
        ],
        absences: [Absent(D(2026, 5, 4), AbsenceTypes.SickDay, 0m), Absent(D(2026, 5, 25), AbsenceTypes.Vacation, 7.4m)]);

    public static FrozenMonthCase CustomaryDayJune2026() => Month(
        "03-customary-day-june-2026", 2026, 6,
        [Piece(D(2026, 6, 1), D(2026, 6, 30), Config("HK", D(2026, 6, 1)))],
        Work(2026, 6, 7.40m, 1, 2, 3, 4, 8, 9, 10, 11, 12, 15, 16, 17, 18, 19, 22, 23, 24, 25, 26, 29, 30),
        customs: [PaidDayOff(D(2026, 6, 5))]);

    public static FrozenMonthCase ReducedAbsenceSeptember2026() => Month(
        "04-reduced-absence-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30), Config("HK", D(2026, 9, 1)))],
        [
            .. Work(2026, 9, 7.40m, Sep26Weekdays.Except([7, 8]).ToArray()),
            .. Work(2026, 9, 3.00m, 7),
        ],
        absences:
        [
            Absent(D(2026, 9, 7), AbsenceTypes.Vacation, 7.4m),
            Absent(D(2026, 9, 8), AbsenceTypes.LeaveWithoutPay, 7.4m),
        ]);

    public static FrozenMonthCase DailyCapAndCapPaidOutSeptember2026() => Month(
        "05-daily-cap-and-cap-paid-out-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30),
            Config("HK", D(2026, 9, 1), plusCap: 5m, aboveCap: "PAY_1_1", dailyCap: 13m))],
        [
            .. Work(2026, 9, 7.40m, Sep26Weekdays.Except([9]).ToArray()),
            .. Work(2026, 9, 15.00m, 9),
        ],
        opening: 2.00m);

    public static FrozenMonthCase CapExceptionSeptember2026() => Month(
        "06-cap-exception-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30),
            Config("HK", D(2026, 9, 1), plusCap: 5m, aboveCap: "FORFEIT"), capException: true)],
        Work(2026, 9, 7.40m, Sep26Weekdays),
        opening: 10.00m);

    public static FrozenMonthCase LeaverSeptember2026() => Month(
        "07-leaver-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30), Config("HK", D(2026, 9, 1)))],
        Work(2026, 9, 8.00m, 1, 2, 3, 4, 7, 8, 9, 10, 11, 14, 15, 16),
        opening: 1.40m,
        cutoff: D(2026, 9, 15));

    public static FrozenMonthCase PartTime0625HalfEvenSeptember2026() => Month(
        "21-part-time-0625-half-even-day-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30), Config("HK", D(2026, 9, 1)), 0.625m)],
        Work(2026, 9, 5.00m, Sep26Weekdays.Except([1]).ToArray()),
        absences: [Absent(D(2026, 9, 1), AbsenceTypes.SickDay, 0m)]);

    // AC at half time; 24 December is a custom given as full-time hours, and is not worked.
    public static FrozenMonthCase ChristmasCustomaryHoursDecember2026() => Month(
        "10-half-time-ac-december-2026-customary-hours", 2026, 12,
        [Piece(D(2026, 12, 1), D(2026, 12, 31), Config("AC", D(2026, 12, 1)), 0.5m)],
        Work(2026, 12, 3.70m, 1, 2, 3, 4, 7, 8, 9, 10, 11, 14, 15, 16, 17, 18, 21, 22, 23, 28, 29, 30),
        absences: [Absent(D(2026, 12, 31), AbsenceTypes.Vacation, 3.7m)],
        customs: [PaidDayOff(D(2026, 12, 24), "HOURS", hours: 3.25m)]);

    // Office hours 08:00-15:40 are the credit basis; 5 June is paid off from 12:00, 11 June is a care day.
    public static FrozenMonthCase OfficeHoursAndCustomFromTime()
    {
        var windows = new[]
        {
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday,
        }.Select(day => new OfficeHoursWindow(day, new TimeOnly(8, 0), new TimeOnly(15, 40))).ToList();

        return Month(
            "11-office-hours-basis-and-custom-from-time-june-2026", 2026, 6,
            [Piece(D(2026, 6, 1), D(2026, 6, 30),
                Config("PROSA", D(2026, 6, 1), creditBasis: "OFFICE_HOURS", officeHours: windows), 0.5m)],
            [
                .. Work(2026, 6, 3.70m, 1, 2, 3, 4, 8, 9, 10, 12, 15, 16, 17, 18, 19, 22, 23, 24, 25, 26, 29, 30),
                .. Work(2026, 6, 1.00m, 5),
            ],
            absences: [Absent(D(2026, 6, 11), AbsenceTypes.CareDay, 0m)],
            customs: [PaidDayOff(D(2026, 6, 5), "FROM_TIME", fromTime: new TimeOnly(12, 0))]);
    }

    // A leaver at an institution with a plus cap paid 1:1, with a manager's exception on the month.
    public static FrozenMonthCase LeaverWithCapAndExceptionSeptember2026() => Month(
        "22-leaver-with-cap-and-exception-september-2026", 2026, 9,
        [Piece(D(2026, 9, 1), D(2026, 9, 30),
            Config("HK", D(2026, 9, 1), plusCap: 5m, aboveCap: "PAY_1_1"), capException: true)],
        Work(2026, 9, 8.00m, 1, 2, 3, 4, 7, 8, 9, 10, 11, 14, 15),
        opening: 1.40m,
        cutoff: D(2026, 9, 15));

    // Employed from Wednesday 16 September; the entry on the 15th is before employment.
    public static FrozenMonthCase StartsMidMonthSeptember2026() => Month(
        "23-starts-16-september-2026", 2026, 9,
        [Piece(D(2026, 9, 16), D(2026, 9, 30), Config("HK", D(2026, 9, 16)))],
        [
            .. Work(2026, 9, 7.40m, 15),
            .. Work(2026, 9, 8.00m, 16, 17, 18, 21, 22, 23, 24, 25, 28, 29, 30),
        ]);

    public static FrozenMonthCase LeaveAndReenterFlexSeptember2026()
    {
        var config = Config("HK", D(2026, 9, 1));
        return Month(
            "08-leaves-and-reenters-flex-september-2026", 2026, 9,
            [
                Piece(D(2026, 9, 1), D(2026, 9, 11), config),
                Piece(D(2026, 9, 12), D(2026, 9, 20), config, onFlex: false),
                Piece(D(2026, 9, 21), D(2026, 9, 30), config),
            ],
            [
                .. Work(2026, 9, 8.00m, 1, 2, 3, 4, 7, 8, 9, 10, 11),
                .. Work(2026, 9, 10.00m, 14, 15, 16, 17, 18),
                .. Work(2026, 9, 7.00m, 21, 22, 23, 24, 25, 28, 29, 30),
            ],
            opening: -1.00m);
    }
}
