/**
 * The send command's 422 for blank weekdays, as the server writes it (plan PLAN-s154 contract K1:
 * today's coverage fields plus `kind`, `blankDays`, `hoursUnderNorm`). One month, March 2026:
 * 22 weekdays, no public holiday, Fridays on the 6th, 13th, 20th and 27th. 23.68 hours is four
 * blank Fridays at a 5.92-hour norm (REF A4).
 *
 * Plain data with its own reason type, so it compiles without the dialog's module.
 */
export type FixtureReason = 'no-employment-record' | 'no-agreement-configuration' | 'no-office-hours' | 'ahead'

export interface FixtureBlankDay {
  date: string
  canAccept: boolean
  reason: FixtureReason | null
}

export interface BlankDaysBody {
  error: string
  message: string
  missingDays: string[]
  coveredDays: number
  totalWorkdays: number
  kind: 'coverage'
  blankDays: FixtureBlankDay[]
  hoursUnderNorm: number | null
}

const ok = (date: string): FixtureBlankDay => ({ date, canAccept: true, reason: null })
const no = (date: string, reason: FixtureReason): FixtureBlankDay => ({ date, canAccept: false, reason })

function body(blankDays: FixtureBlankDay[], hoursUnderNorm: number | null): BlankDaysBody {
  return {
    error: 'Ikke alle arbejdsdage er dækket',
    message: 'Følgende arbejdsdage mangler registreringer',
    missingDays: blankDays.map((d) => d.date),
    coveredDays: 22 - blankDays.length,
    totalWorkdays: 22,
    kind: 'coverage',
    blankDays,
    hoursUnderNorm,
  }
}

export const fourFridays = body(
  [ok('2026-03-06'), ok('2026-03-13'), ok('2026-03-20'), ok('2026-03-27')],
  23.68,
)

/** A second answer after "Send alligevel": Wednesday the 18th has become blank too. */
export const fiveDays = body(
  [ok('2026-03-06'), ok('2026-03-13'), ok('2026-03-18'), ok('2026-03-20'), ok('2026-03-27')],
  29.6,
)

/** Blank days the person may accept that count no hours: every one is off the flex scheme. */
export const offFlexScheme = body([ok('2026-03-06'), ok('2026-03-13')], null)

export const noEmploymentRecord = body([no('2026-03-09', 'no-employment-record')], null)
export const noAgreementConfiguration = body([no('2026-03-10', 'no-agreement-configuration')], null)
export const noOfficeHours = body([no('2026-03-19', 'no-office-hours')], null)
export const ahead = body([no('2026-03-27', 'ahead')], null)

/** Two days that can be accepted beside one with no record and one still ahead. */
export const mixed = body(
  [ok('2026-03-06'), no('2026-03-09', 'no-employment-record'), ok('2026-03-13'), no('2026-03-31', 'ahead')],
  11.84,
)
