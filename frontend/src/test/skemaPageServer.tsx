/**
 * S155 TASK-15509-T — a fake server for the month page's tests (criteria A-6 to A-14, B-4, C-3).
 * It keeps what was saved, so a read after a save answers the new figures, and it can hold any kind
 * of request so that a test answers it late or never. Test files mock `useAuth` themselves.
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
  }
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
  /** The next answers of a kind, used instead of the computed one. */
  next: Partial<Record<Kind, (Reply | typeof DROPPED)[]>> = {}
  /** Requests of these kinds wait; a predicate narrows it to some addresses. */
  private holding = new Map<Kind, (url: string) => boolean>()

  hold(kind: Kind, only: (url: string) => boolean = () => true) {
    this.holding.set(kind, only)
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

  private april(): SkemaMonthData {
    return {
      ...march(), month: 4, daysInMonth: 30, dailyNorm: [], days: [], workTime: [], minimumRest: [],
      entries: [{ date: '2026-04-03', projectCode: 'DRIFT', hours: 2 }],
    }
  }

  private compute(kind: Kind, url: string, body: SaveBody | undefined): Reply {
    const isApril = url.includes('month=4')
    switch (kind) {
      case 'month':
        return ok(isApril ? this.april() : structuredClone(this.march))
      case 'summary':
        return ok({ ...marchSummary, entitlements: [{ type: 'VACATION', remaining: isApril ? 10 : this.vacationLeft }] })
      case 'compliance':
        return ok({
          ruleId: 'EU_WTD', employeeId: 'emp001', success: true, violations: [],
          warnings: [{ violationType: 0, date: marchDate(2), severity: 0, message: isApril ? 'Advarsel for april' : this.warning }],
        })
      case 'send':
        return ok({ periodId: 'per-1', status: 'EMPLOYEE_APPROVED' })
      case 'save':
        return ok(body ? {} : {})
      default:
        return ok({})
    }
  }

  /** Stores what a save that answered 200 carried. */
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
    this.march = {
      ...m,
      entries: [...entries, ...(body.entries ?? [])],
      absences: [...absences, ...(body.absences ?? []).map((a) => ({ ...a, feriedage: 1, creditedHours: a.hours }))],
    }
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
    const computed = this.next[kind]?.shift() ?? this.compute(kind, url, body)
    const settle = (r: Reply | typeof DROPPED) => {
      if (r === DROPPED) throw new TypeError('Failed to fetch')
      if (kind === 'save' && body && r.status === 200) this.store(body)
      return wire(r)
    }
    if (!this.holding.get(kind)?.(url)) return Promise.resolve().then(() => settle(computed))
    return new Promise<Reply | typeof DROPPED>((resolve) => {
      this.held.push({
        kind,
        url,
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
