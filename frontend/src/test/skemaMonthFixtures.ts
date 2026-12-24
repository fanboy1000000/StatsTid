/**
 * March 2026 as the month read serves it, for the blank-day tests (plan PLAN-s154, REF A4): 22
 * weekdays, no public holiday, Fridays on the 6th, 13th, 20th and 27th. Plain data.
 */
import type { SkemaMonthData } from '../types'

/** The month read's change marker (PLAN-s157 K1). The page only hands it back, so any text will do.
    The fake server answers its own. */
export const MONTH_TOKEN = 'month-token'

export type Approval = NonNullable<SkemaMonthData['approval']>
export type DayRow = SkemaMonthData['days'][number]

const PROJECT = { projectId: 'p-drift', projectCode: 'DRIFT', projectName: 'Drift & support', sortOrder: 0 }
const VACATION = { type: 'VACATION', label: 'Ferie', fullDayOnly: false }

export const marchDate = (d: number) => `2026-03-${String(d).padStart(2, '0')}`
export const isWeekend = (d: number) => [0, 6].includes(new Date(2026, 2, d).getDay())
const DAYS = Array.from({ length: 31 }, (_, i) => i + 1)
export const WEEKDAYS = DAYS.filter((d) => !isWeekend(d))
export const FRIDAYS = [6, 13, 20, 27]

export function approval(status: Approval['status'], blankDays: number[] = []): Approval {
  return {
    periodId: 'per-1',
    status,
    employeeDeadline: '2026-04-05',
    managerDeadline: '2026-04-10',
    employeeApprovedAt: null,
    rejectionReason: null,
    version: 3,
    blankWeekdays: blankDays.map(marchDate),
  }
}

export interface MarchOptions {
  /** The norm and planned hours of a weekday. */
  norm?: (d: number) => number
  /** The weekdays worked from 08:00, each for its norm unless `end` says otherwise. */
  worked?: number[]
  end?: string
  /** Changes to one day's served row. */
  row?: (d: number) => Partial<DayRow>
  approval?: Approval | null
}

export function march({ norm = () => 7.4, worked = [], end = '15:24', row = () => ({}), approval = null }: MarchOptions = {}): SkemaMonthData {
  return {
    year: 2026,
    month: 3,
    monthToken: MONTH_TOKEN,
    daysInMonth: 31,
    projects: [PROJECT],
    absenceTypes: [VACATION],
    entries: [],
    absences: [],
    approval,
    employeeDeadline: '2026-04-05',
    managerDeadline: '2026-04-10',
    workTime: worked.map((d) => ({ date: marchDate(d), intervals: [{ start: '08:00', end, invalid: false }] })),
    dailyNorm: DAYS.map((d) => ({ date: marchDate(d), hours: isWeekend(d) ? 0 : norm(d) })),
    rowPreferences: {
      configured: true,
      projects: [PROJECT],
      absenceTypes: [{ ...VACATION, sortOrder: 0 }],
    },
    catalogs: { projects: [PROJECT], absenceTypes: [VACATION] },
    boundaryWorkTime: [],
    fullDayNormAtMonthEnd: 7.4,
    consumptionBasis: [],
    minimumRest: DAYS.map((d) => ({ date: marchDate(d), hours: 11 })),
    days: DAYS.map((d) => ({
      date: marchDate(d),
      plannedHours: isWeekend(d) ? 0 : norm(d),
      closureDay: false,
      customaryDay: false,
      customaryDayHours: 0,
      onFlexScheme: true,
      flexDailyCreditCapHours: null,
      ...row(d),
    })),
  }
}

/** The `/summary` read of March 2026: only the Flex card's figure from the month matters here. */
export const marchSummary = {
  employeeId: 'emp001',
  periodVersion: 2,
  year: 2026,
  month: 3,
  flexBalance: 4.2,
  flexBalanceMonth: '2026-02',
  flexOutcome: null,
  flexDelta: 99.9,
  vacationDaysUsed: 0,
  vacationDaysEntitlement: 25,
  normHoursExpected: 162.8,
  normHoursActual: 0,
  overtimeHours: 0,
  agreementCode: 'AC',
  hasMerarbejde: true,
  entitlements: [],
  overtimeBalance: null,
}
