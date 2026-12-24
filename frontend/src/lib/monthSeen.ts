// The last known month (S157 PLAN-s157 K3): per absence (date and type) its hours and vacation days,
// and the month's status and version. It is what "Godkend måned" compares what the server holds with
// besides the screen, and it holds the lines that name a change of vacation days. It changes only by a
// load (the first in silence, a later one by Table B) and by a save's answer or read-back (Table A).

import type { SkemaMonthData } from '../types'

/** Four decimals, half away from zero, on the number as written (not on its binary value). */
export function round4(n: number): number {
  if (Math.abs(n) < 1e-6) return 0 // written with an exponent, and 0 at four decimals
  const [whole, fraction = ''] = String(Math.abs(n)).split('.')
  const units = Math.floor((Number(whole + fraction.padEnd(5, '0').slice(0, 5)) + 5) / 10)
  return (Math.sign(n) * units) / 10000
}

/** A missing value and 0 are the same. */
const same = (a: number | null | undefined, b: number | null | undefined) => round4(a ?? 0) === round4(b ?? 0)

/** An absence as a read or a save's answer holds it. */
export interface StoredAbsence {
  date: string
  absenceType: string
  hours: number
  feriedage?: number | null
}

/** One named change of vacation days: the first value named and the newest. */
export interface DaysLine {
  key: string
  type: string
  date: string
  from: number
  to: number
}

const keyOf = (a: StoredAbsence) => `${a.absenceType}:${a.date}`
const monthOf = (data: { year: number; month: number }) => `${data.year}-${data.month}`
const SENT_OR_APPROVED = ['SUBMITTED', 'EMPLOYEE_APPROVED', 'APPROVED']

export class MonthSeen {
  private month: string | null = null
  private known = new Map<string, { hours: number; days: number }>()
  private status: string | null = null
  private statusVersion: number | null = null
  private named = new Map<string, DaysLine>()
  /** Per day, the number of the newest save whose answer has been taken in since the load. */
  private taken = new Map<string, number>()
  private listeners = new Set<() => void>()
  private version = 0

  subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener)
    return () => { this.listeners.delete(listener) }
  }

  getVersion = (): number => this.version

  private changed() {
    this.version += 1
    for (const l of [...this.listeners]) l()
  }

  lines(): DaysLine[] {
    return [...this.named.values()]
  }

  private name(key: string, from: number, to: number) {
    const first = this.named.get(key)?.from ?? from
    if (same(first, to)) this.named.delete(key)
    else this.named.set(key, { key, type: key.slice(0, -11), date: key.slice(-10), from: first, to })
  }

  dismiss(key: string) {
    if (this.named.delete(key)) this.changed()
  }

  clearLines() {
    if (this.named.size === 0) return
    this.named.clear()
    this.changed()
  }

  /** The lines as they are now, to ask later what has been named since. */
  mark(): Map<string, number> {
    return new Map([...this.named].map(([key, line]) => [key, line.to]))
  }

  /** True when a line has appeared or changed since `mark`, leaving out the cells in `except`. */
  namedSince(mark: ReadonlyMap<string, number>, except: readonly string[]): boolean {
    return [...this.named].some(([key, line]) => mark.get(key) !== line.to && !except.includes(key))
  }

  /** The cells whose vacation days in `data` (of the month held) differ from the ones known: key, the
      days known, the days read. */
  daysChanges(data: SkemaMonthData): [string, number, number][] {
    const stored = new Map(data.absences.map((a) => [keyOf(a), a]))
    return [...new Set([...this.known.keys(), ...stored.keys()])].flatMap((key): [string, number, number][] => {
      const was = this.known.get(key)?.days ?? 0
      const now = round4(stored.get(key)?.feriedage ?? 0)
      return same(was, now) ? [] : [[key, was, now]]
    })
  }

  /** True when the cell has a line once its vacation days are `days`: none for a value back at the
      first one named. Holds before and after a load of that value. */
  hasLine(key: string, days: number): boolean {
    return !same(this.named.get(key)?.from ?? this.known.get(key)?.days, days)
  }

  /** A month was loaded. Another month than the one held is taken in silence; the one held names each
      row whose vacation days differ, whatever its hours are (Table B). */
  load(data: SkemaMonthData) {
    if (this.month === monthOf(data)) {
      for (const [key, was, now] of this.daysChanges(data)) this.name(key, was, now)
    } else this.named.clear()
    this.month = monthOf(data)
    this.known = new Map(data.absences.map((a) => [keyOf(a), { hours: round4(a.hours), days: round4(a.feriedage ?? 0) }]))
    this.status = data.approval?.status ?? null
    this.statusVersion = data.approval?.version ?? null
    this.taken.clear()
    this.changed()
  }

  /** What to say when the status or version read is not the one last known, else null. */
  statusChange(data: SkemaMonthData): string | null {
    const status = data.approval?.status ?? null
    if (status === this.status && (data.approval?.version ?? null) === this.statusVersion) return null
    if (status !== this.status) {
      if (status === 'REJECTED') return 'Måneden er afvist'
      if (status === 'APPROVED') return 'Måneden er godkendt'
      if (status === 'EMPLOYEE_APPROVED' || status === 'SUBMITTED') return 'Måneden er allerede sendt'
      if (status === 'DRAFT' && SENT_OR_APPROVED.includes(this.status ?? '')) return 'Måneden er genåbnet'
    }
    return 'Måneden er ændret imens'
  }

  /** A save's answer (Table A), for the days it holds. A day whose later save has already been taken
      in is left as it is. */
  takeAnswer(
    seq: number,
    month: { year: number; month: number },
    days: readonly { date: string; absences: readonly StoredAbsence[] }[],
    posted: ReadonlyMap<string, number>,
    screen: (key: string) => number | undefined,
  ) {
    if (this.month !== monthOf(month)) return
    for (const day of days) {
      if ((this.taken.get(day.date) ?? 0) > seq) continue
      this.taken.set(day.date, seq)
      this.takeDay(day.date, day.absences, posted, screen)
    }
    this.changed()
  }

  /** Remembers which answers are in, so that a read begun now is not used over a later one. */
  readBegins(): (date: string) => boolean {
    const before = new Map(this.taken)
    return (date) => this.taken.get(date) === before.get(date)
  }

  /** A read-back of an unsure save (Table A), for the days of its cells. */
  takeRead(
    data: SkemaMonthData,
    dates: Iterable<string>,
    posted: ReadonlyMap<string, number>,
    screen: (key: string) => number | undefined,
  ) {
    if (this.month !== monthOf(data)) return
    for (const date of new Set(dates)) {
      this.takeDay(date, data.absences.filter((a) => a.date === date), posted, screen)
    }
    this.changed()
  }

  /** Table A, the first row that fits, for each absence stored or known on the day. `posted`: the
      cells the save posted or cleared, with the hours it posted (0 for a clear). */
  private takeDay(
    date: string,
    absences: readonly StoredAbsence[],
    posted: ReadonlyMap<string, number>,
    screen: (key: string) => number | undefined,
  ) {
    const stored = new Map(absences.map((a) => [keyOf(a), a]))
    for (const key of new Set([...stored.keys(), ...[...this.known.keys()].filter((k) => k.slice(-10) === date)])) {
      const row = stored.get(key)
      const known = this.known.get(key)
      const hours = round4(row?.hours ?? 0)
      const days = round4(row?.feriedage ?? 0)
      if (!same(hours, screen(key))) continue
      const sent = posted.get(key)
      // shortcut(QUAL-371): a row taken in silence leaves an earlier line for it as it was named, so the
      // line can be older than the field; upgrade when a person is misled by such a line.
      const own = sent !== undefined && !same(sent, known?.hours)
      if (!own && !same(days, known?.days)) this.name(key, known?.days ?? 0, days)
      if (row) this.known.set(key, { hours, days })
      else this.known.delete(key)
    }
  }
}

/** Where the stored month differs from the screen: cells by their hours, days by their clock times,
    and the cells stored in more than one row (which the screen cannot show). */
export function screenDifferences<I>(
  data: SkemaMonthData,
  screen: { cells: ReadonlyMap<string, number>; days: ReadonlyMap<string, I[]> },
  sameTimes: (shown: I[], stored: SkemaMonthData['workTime'][number]['intervals']) => boolean,
): { cells: string[]; times: string[]; doubled: string[] } {
  const stored = new Map<string, number>()
  const doubled = new Set<string>()
  const rows: [string, number][] = [
    ...data.entries.map((e): [string, number] => [`${e.projectCode ?? ''}:${e.date}`, e.hours]),
    ...data.absences.map((a): [string, number] => [keyOf(a), a.hours]),
  ]
  for (const [key, hours] of rows) {
    if (stored.has(key)) doubled.add(key)
    stored.set(key, hours)
  }
  const cells = [...new Set([...screen.cells.keys(), ...stored.keys()])]
    .filter((key) => !doubled.has(key) && !same(screen.cells.get(key), stored.get(key)))
  const workTime = new Map(data.workTime.map((w) => [w.date, w.intervals]))
  const times = [...new Set([...screen.days.keys(), ...workTime.keys()])]
    .filter((date) => !sameTimes(screen.days.get(date) ?? [], workTime.get(date) ?? []))
  return { cells, times: times.sort(), doubled: [...doubled] }
}

/** "14-10-2025" from "2025-10-14". */
export const dashDate = (date: string) => date.split('-').reverse().join('-')

const daysText = (n: number) => String(round4(n)).replace('.', ',')

/** The line that names a change; `label` is the row's own, used for another type than vacation. */
export function daysLineText(line: DaysLine, label: string): string {
  const change = `for ${dashDate(line.date)} er ændret fra ${daysText(line.from)} til ${daysText(line.to)}`
  return line.type === 'VACATION' ? `Feriedage ${change}` : `${label} ${change} dage`
}
