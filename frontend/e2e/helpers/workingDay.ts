import { nonBoundaryWeekday, nonceWeekdayIndex } from './dates'

/**
 * True when `iso` (YYYY-MM-DD) is a Danish public holiday: the list of `DanishCalendar.HolidaysIn`
 * (src/SharedKernel/StatsTid.SharedKernel/Calendar/DanishCalendar.cs; ADR-043 D9): New Year's Day,
 * Maundy Thursday, Good Friday, Easter Sunday, Easter Monday, Ascension Day, Whit Sunday, Whit Monday,
 * Christmas Day, Boxing Day, and Store Bededag (Easter + 26) before 2024. A public holiday plans 0
 * hours, and a save refuses paid absence there, so a journey that registers must use a working day.
 * (The same list as skema-registration.spec.ts keeps locally; that spec is left as it is.)
 */
export function isDanishPublicHoliday(iso: string): boolean {
  const year = Number(iso.slice(0, 4))
  // Easter Sunday, the Gregorian computus (anonymous algorithm), as DanishCalendar.ComputeEasterSunday.
  const a = year % 19
  const b = Math.floor(year / 100)
  const c = year % 100
  const h = (19 * a + b - Math.floor(b / 4) - Math.floor((b - Math.floor((b + 8) / 25) + 1) / 3) + 15) % 30
  const l = (32 + 2 * (b % 4) + 2 * Math.floor(c / 4) - h - (c % 4)) % 7
  const m = Math.floor((a + 11 * h + 22 * l) / 451)
  const easter = Date.UTC(year, Math.floor((h + l - 7 * m + 114) / 31) - 1, ((h + l - 7 * m + 114) % 31) + 1)
  const fromEaster = (days: number) => new Date(easter + days * 86_400_000).toISOString().slice(0, 10)
  const holidays = [
    `${year}-01-01`,
    ...[-3, -2, 0, 1, 39, 49, 50].map(fromEaster),
    `${year}-12-25`,
    `${year}-12-26`,
    ...(year < 2024 ? [fromEaster(26)] : []),
  ]
  return holidays.includes(iso)
}

/**
 * The nonce-rotated mid-month weekday of (year, month), stepping on through the band past any public
 * holiday. The band holds at least 9 weekdays and at most 3 holidays in any month (Easter week), so a
 * working day is always found.
 */
export function registrationDay(nonce: number, year: number, month: number): string {
  for (let step = 0; step < 31; step++) {
    const iso = nonBoundaryWeekday(year, month, nonceWeekdayIndex(nonce, year, month, step))
    if (!isDanishPublicHoliday(iso)) return iso
  }
  throw new Error(`no working day in the mid-month band of ${year}-${month}`)
}
