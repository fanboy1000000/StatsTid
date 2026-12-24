/**
 * S155 TASK-15509-T — a fake server for the month page's tests (criteria A-6 to A-14, B-4, C-3).
 * It keeps what was saved, so a read after a save answers the new figures, and it can hold any kind
 * of request so that a test answers it late or never. Test files mock `useAuth` themselves.
 *
 * S157 (PLAN-s157 K1 to K3): the month read carries `monthToken`, a save answers the absences of the
 * days it touched, a send with a token that is not the stored month's answers 409, and a test changes
 * stored rows as "somebody else". The token is opaque to the page, so its form here is not the
 * server's.
 */
import { MemoryRouter } from 'react-router'
import { act, fireEvent, screen } from '@testing-library/react'
import { vi } from 'vitest'
import { SkemaPage } from '../pages/SkemaPage'
import { renderWithCalendar } from './renderWithCalendar'
import { march, marchDate, marchSummary } from './skemaMonthFixtures'
import { storeTestLogin } from './login'
import type { SkemaMonthData } from '../types'

export type Kind = 'month' | 'summary' | 'compliance' | 'save' | 'send' | 'reopen' | 'prefs'

export interface Reply {
  status: number
  body: unknown
}
/** No answer at all: the request fails as a network error. */
export const DROPPED = 'dropped' as const

export interface Held {
  kind: Kind
  url: string
  /** A save: stores it now, without answering. The answer is the one of this moment. */
  commit: () => void
  /** Sends the answer computed when the request was made, or `reply` in its place. */
  answer: (reply?: Reply | typeof DROPPED) => Promise<void>
}

export interface SaveBody {
  entries: { date: string; projectCode: string; hours: number }[] | null
  absences: { date: string; absenceType: string; hours: number }[] | null
  workTime: { date: string; intervals: { start: string; end: string }[] }[] | null
  cleared?: {
    entries: { date: string; projectCode: string }[] | null
    absences: { date: string; absenceType: string }[] | null
    workTime?: { date: string }[] | null
  }
}

export interface Send {
  url: string
  body: { monthToken?: string; acknowledgedBlankDays?: string[] } | undefined
}

/** Four decimals, a half away from zero, on the number as written (the column is NUMERIC(8,4)). */
export function stored4(n: number): number {
  const [whole, fraction = ''] = String(n).split('.')
  const digits = BigInt(whole + fraction.padEnd(5, '0').slice(0, 5))
  return Number((digits + 5n) / 10n) / 10000
}

const wire = ({ status, body }: Reply) => ({
  ok: status >= 200 && status < 300,
  status,
  headers: new Headers(),
  json: async () => body,
  text: async () => JSON.stringify(body),
})

export const ok = (body: unknown = {}): Reply => ({ status: 200, body })
export const failed = (status: number, body: unknown = { error: 'boom' }): Reply => ({ status, body })

export class FakeServer {
  /** March as it is stored; a save changes it. */
  march: SkemaMonthData = march()
  /** Days of vacation left, as the balance read answers. */
  vacationLeft = 25
  /** The one warning of the rest check. */
  warning = 'Advarsel fra start'
  /** Every request, in order. */
  log: { kind: Kind; url: string }[] = []
  held: Held[] = []
  saves: SaveBody[] = []
  /** Every send, in order. */
  sends: Send[] = []
  /** Run when a send arrives, before its token is judged. */
  beforeSend?: () => void
  /** Vacation days of an absence that a save stores. */
  vacationDays: (hours: number) => number = () => 1
  /** Run after a save is stored: what the server does to other rows of the month. */
  afterStore?: (body: SaveBody) => void
  /** The next answers of a kind, used instead of the computed one. */
  next: Partial<Record<Kind, (Reply | typeof DROPPED)[]>> = {}
  /** Requests of these kinds wait; a predicate narrows it to some addresses. */
  private holding = new Map<Kind, (url: string) => boolean>()

  hold(kind: Kind, only: (url: string) => boolean = () => true) {
    this.holding.set(kind, only)
  }
  /** Holds the month reads made once a send has been made, not the read before it (PLAN-s157 K3). */
  holdReadsAfterSend(only: (url: string) => boolean = () => true) {
    this.hold('month', (url) => this.sends.length > 0 && only(url))
  }
  release(kind: Kind) {
    this.holding.delete(kind)
  }
  /** How many requests of a kind were made since `mark` (a length of `log`). */
  asked(kind: Kind, mark = 0) {
    return this.log.slice(mark).filter((r) => r.kind === kind).length
  }
  heldOf(kind: Kind) {
    return this.held.filter((h) => h.kind === kind)
  }

  /** The fingerprint of what the month read of March shows. */
  token(month: SkemaMonthData = this.march): string {
    const rows = [
      ...month.entries.map((e) => `E|${e.date}|${e.projectCode}|${stored4(e.hours)}`),
      ...month.absences.map((a) => `A|${a.date}|${a.absenceType}|${stored4(a.hours)}|${a.feriedage}`),
      ...month.workTime.map((w) => `W|${w.date}|${w.intervals.map((i) => `${i.start}-${i.end}`).join(';')}`),
    ].sort()
    const p = month.approval
    return [month.month, p ? `${p.periodId}|${p.status}|${p.version}` : '-', ...rows].join('\n')
  }

  // ── "Somebody else": stored rows change while the page is open ──

  otherSetsAbsence(date: string, hours: number, feriedage: number | null, absenceType = 'VACATION') {
    const others = this.march.absences.filter((a) => !(a.date === date && a.absenceType === absenceType))
    this.march = { ...this.march, absences: [...others, { date, absenceType, hours, feriedage, creditedHours: hours }] }
  }
  otherSetsEntry(date: string, projectCode: string, hours: number) {
    const others = this.march.entries.filter((e) => !(e.date === date && e.projectCode === projectCode))
    this.march = { ...this.march, entries: [...others, { date, projectCode, hours }] }
  }
  otherSetsTimes(date: string, start: string, end: string) {
    const others = this.march.workTime.filter((w) => w.date !== date)
    this.march = { ...this.march, workTime: [...others, { date, intervals: [{ start, end, invalid: false }] }] }
  }
  otherSetsApproval(approval: SkemaMonthData['approval']) {
    this.march = { ...this.march, approval }
  }

  private april(): SkemaMonthData {
    return {
      ...march(), month: 4, daysInMonth: 30, dailyNorm: [], days: [], workTime: [], minimumRest: [],
      entries: [{ date: '2026-04-03', projectCode: 'DRIFT', hours: 2 }],
    }
  }

  private compute(kind: Kind, url: string, body: SaveBody | undefined): Reply {
    const isApril = url.includes('month=4')
    switch (kind) {
      case 'month': {
        const month = isApril ? this.april() : structuredClone(this.march)
        return ok({ ...month, monthToken: this.token(month) })
      }
      case 'summary':
        return ok({ ...marchSummary, entitlements: [{ type: 'VACATION', remaining: isApril ? 10 : this.vacationLeft }] })
      case 'compliance':
        return ok({
          ruleId: 'EU_WTD', employeeId: 'emp001', success: true, violations: [],
          warnings: [{ violationType: 0, date: marchDate(2), severity: 0, message: isApril ? 'Advarsel for april' : this.warning }],
        })
      case 'send': {
        // The month's status is judged first, the token second (ApprovalEndpoints.cs).
        const status = this.march.approval?.status
        if (status !== undefined && !['DRAFT', 'SUBMITTED', 'REJECTED'].includes(status)) {
          return failed(409, {
            error: `Cannot send period with status ${status}. Only DRAFT, SUBMITTED, or REJECTED periods can be sent.`,
          })
        }
        const sent = (body as Send['body'])?.monthToken
        if (sent !== undefined && sent !== this.token()) {
          return failed(409, {
            error: 'month_changed_since_read',
            message: 'Måneden er ændret, siden den blev læst. Se timerne igennem, og send den igen.',
          })
        }
        return ok({ periodId: 'per-1', status: 'EMPLOYEE_APPROVED' })
      }
      case 'save':
        return ok(body ? {} : {})
      default:
        return ok({})
    }
  }

  /** Stores what a save carried. */
  private store(body: SaveBody) {
    const m = this.march
    const entries = m.entries.filter(
      (e) => !body.cleared?.entries?.some((c) => c.date === e.date && c.projectCode === e.projectCode)
        && !body.entries?.some((c) => c.date === e.date && c.projectCode === e.projectCode),
    )
    const absences = m.absences.filter(
      (a) => !body.cleared?.absences?.some((c) => c.date === a.date && c.absenceType === a.absenceType)
        && !body.absences?.some((c) => c.date === a.date && c.absenceType === a.absenceType),
    )
    const workTime = m.workTime.filter(
      (w) => !body.cleared?.workTime?.some((c) => c.date === w.date) && !body.workTime?.some((c) => c.date === w.date),
    )
    this.march = {
      ...m,
      entries: [...entries, ...(body.entries ?? []).map((e) => ({ ...e, hours: stored4(e.hours) }))],
      absences: [...absences, ...(body.absences ?? []).map((a) => ({
        ...a, hours: stored4(a.hours), feriedage: this.vacationDays(stored4(a.hours)), creditedHours: stored4(a.hours),
      }))],
      workTime: [...workTime, ...(body.workTime ?? []).map((w) => ({
        date: w.date, intervals: w.intervals.map((i) => ({ start: i.start, end: i.end, invalid: false })),
      }))],
    }
    this.afterStore?.(body)
  }

  /** The `days` of a save's answer: each touched day with its absences as stored now (K2). */
  private daysOf(body: SaveBody) {
    const rows = [
      body.entries, body.absences, body.workTime,
      body.cleared?.entries, body.cleared?.absences, body.cleared?.workTime,
    ].flatMap((list) => list ?? [])
    return [...new Set(rows.map((r) => r.date))].sort().map((date) => ({
      date,
      absences: this.march.absences.filter((a) => a.date === date)
        .map(({ absenceType, hours, feriedage }) => ({ date, absenceType, hours, feriedage })),
    }))
  }

  fetch = (url: string, init?: RequestInit): Promise<unknown> => {
    const method = init?.method ?? 'GET'
    const kind: Kind | null =
      url.includes('/month') && url.includes('/api/skema/') ? 'month'
        : url.includes('/summary') ? 'summary'
          : url.includes('/api/compliance/') ? 'compliance'
            : url.includes('/save') ? 'save'
              : method === 'PUT' && url.includes('/row-preferences') ? 'prefs'
                : url.includes('/reopen') ? 'reopen'
                  : url.includes('/api/approval/') ? 'send'
                    : null
    if (kind === null) return Promise.resolve(wire(ok()))
    this.log.push({ kind, url })
    const body = init?.body ? (JSON.parse(String(init.body)) as SaveBody) : undefined
    if (kind === 'save' && body) this.saves.push(body)
    if (kind === 'send') {
      this.sends.push({ url, body: body as Send['body'] })
      this.beforeSend?.()
    }
    const computed = this.next[kind]?.shift() ?? this.compute(kind, url, body)
    let days: unknown
    const commit = () => {
      if (kind !== 'save' || !body || days !== undefined) return
      this.store(body)
      days = this.daysOf(body)
    }
    const settle = (r: Reply | typeof DROPPED) => {
      if (r === DROPPED) throw new TypeError('Failed to fetch')
      if (kind !== 'save' || !body || r.status !== 200) return wire(r)
      commit()
      return wire({ status: 200, body: { ...(r.body as object), saved: 1, days } })
    }
    if (!this.holding.get(kind)?.(url)) return Promise.resolve().then(() => settle(computed))
    return new Promise<Reply | typeof DROPPED>((resolve) => {
      this.held.push({
        kind,
        url,
        commit,
        answer: async (reply) => {
          await act(async () => {
            resolve(reply ?? computed)
            await vi.advanceTimersByTimeAsync(50)
          })
        },
      })
    }).then(settle)
  }
}

export function startServer(mockFetch: ReturnType<typeof vi.fn>): FakeServer {
  const server = new FakeServer()
  localStorage.clear()
  storeTestLogin()
  mockFetch.mockReset()
  mockFetch.mockImplementation(server.fetch)
  return server
}

/** Opens March 2026 and, once it is shown, stops the clock: only `advance` moves it. */
export async function openMarch(today = '2026-03-31') {
  const page = renderWithCalendar(
    today,
    <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
      <SkemaPage />
    </MemoryRouter>,
  )
  await screen.findByRole('button', { name: 'Administrer projekter' })
  vi.useFakeTimers()
  await advance(50)
  return page
}

export const advance = (ms: number) => act(async () => { await vi.advanceTimersByTimeAsync(ms) })

export const cell = (label: string) => screen.getByLabelText(label) as HTMLInputElement

/** Types a value into a cell and leaves it; the save goes one second later. */
export function type(label: string, value: string) {
  const input = cell(label)
  fireEvent.focus(input)
  fireEvent.change(input, { target: { value } })
  fireEvent.blur(input)
}
/** Types a value and lets the save leave. */
export async function typeAndSave(label: string, value: string) {
  type(label, value)
  await advance(1100)
}

/** Month navigation; with a dialog open the button is hidden from the accessibility tree, so it is
    found by its text. */
export async function go(to: 'Næste' | 'Forrige') {
  fireEvent.click(screen.getByText(new RegExp(to)).closest('button')!)
  await advance(100)
}

export async function press(name: string) {
  fireEvent.click(screen.getByRole('button', { name }))
  await advance(100)
}

/** The text of the card with this heading in the balance strip. */
export function card(heading: string): string {
  const label = screen.getByText(heading, { selector: 'p' })
  return (label.parentElement!.textContent ?? '').replace(/\s+/g, ' ')
}

export const monthTitle = () => screen.getByRole('heading', { level: 2, hidden: true }).textContent

/** What the page says in its alerts. */
export const alerts = () =>
  [...document.querySelectorAll('[role="alert"]')].map((e) => (e.textContent ?? '').replace(/\s+/g, ' '))
