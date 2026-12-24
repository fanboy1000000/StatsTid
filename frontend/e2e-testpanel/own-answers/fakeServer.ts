import { test as base, expect, type BrowserContext, type Page, type Request, type Route } from '@playwright/test'
import { copenhagenToday } from '../../src/lib/copenhagenDate'
import cast from '../../src/testpanel/testpanel-cast.json'
import type { SkemaMonthData } from '../../src/types'

/**
 * The own-answers group's server: the test plays the whole backend with `context.route` (the
 * context, not the page, so a second tab and the blank page are answered too). Every `/api/`
 * request is answered here; a request nothing here expects is recorded, answered 501 and fails the
 * test with its method and path when the test ends (the `server` fixture below).
 *
 * Logins are unsigned three-part JWTs: the app decodes them and never checks a signature
 * (src/lib/jwt.ts), and the panel's keeper reads `sub` and `exp`.
 */

export const PROJECT_CODE = 'DRIFT'
export const PROJECT_NAME = 'Drift & support'

const ROLE_OF: Record<string, string> = {
  EMPLOYEE: 'Employee',
  LOCAL_LEADER: 'LocalLeader',
  LOCAL_HR: 'LocalHR',
  LOCAL_ADMIN: 'LocalAdmin',
  GLOBAL_ADMIN: 'GlobalAdmin',
}

export const DORTE = 'demo_styx1_1986'
export const MARIANNE = 'demo_styx1_0025'
export const LAURA = 'demo_styx1_0285'
export const EMIL = 'demo_styx1_0001'

export type Answer = number | 'network'
/** What the server does with a request as it arrives: answer at once, or hold it for the test. */
export type Decision = Answer | 'hold'

export interface Seen {
  id: number
  method: string
  path: string
  query: URLSearchParams
  body: unknown
  /** The `Authorization` header as sent, or null. */
  authorization: string | null
  /** The tab that sent it. */
  page: Page | null
  /** null until answered; the status, or 'network' for a refused connection. */
  answered: Answer | null
  /** Answers a held request. Resolves to an error text when the browser had already cancelled it. */
  settle(answer: Answer, body?: unknown): Promise<string | null>
}

export interface LoginOptions {
  /** Seconds the issued login lasts, counted from the page's own clock. Default 8 hours. */
  lifetimeSec?: number
}

const base64url = (value: unknown) => Buffer.from(JSON.stringify(value)).toString('base64url')

export function bearerOf(authorization: string | null): string | null {
  return authorization ? authorization.replace(/^Bearer\s+/i, '') : null
}

export function subjectOfToken(token: string | null): string | null {
  if (!token) return null
  return (JSON.parse(Buffer.from(token.split('.')[1], 'base64url').toString()) as { sub: string }).sub
}

let tokenCounter = 0

/** An unsigned login for `username`, ending `lifetimeSec` after `nowMs`. Every call makes a distinct token. */
export function makeToken(username: string, nowMs: number, lifetimeSec: number): { token: string; employeeId: string; role: string } {
  const person = cast.people.find(p => p.username === username)
  const role = person ? ROLE_OF[person.roleId] : 'Employee'
  const iat = Math.floor(nowMs / 1000)
  const payload = {
    sub: username,
    role,
    agreement_code: 'HK',
    org_id: 'STYX1',
    scopes: '[]',
    exp: iat + lifetimeSec,
    iat,
    jti: `t${++tokenCounter}`,
  }
  return { token: `${base64url({ alg: 'none', typ: 'JWT' })}.${base64url(payload)}.x`, employeeId: username, role }
}

function dailyNorm(year: number, month: number) {
  const days = new Date(year, month, 0).getDate()
  const out: { date: string; hours: number }[] = []
  for (let d = 1; d <= days; d++) {
    const date = `${year}-${String(month).padStart(2, '0')}-${String(d).padStart(2, '0')}`
    const dow = new Date(`${date}T00:00:00`).getDay()
    out.push({ date, hours: dow === 0 || dow === 6 ? 0 : 7.4 })
  }
  return out
}

/** An empty month grid with one project, as the month read answers it. */
export function fakeMonth(year: number, month: number): SkemaMonthData {
  const project = { projectId: 'p-drift', projectCode: PROJECT_CODE, projectName: PROJECT_NAME, sortOrder: 0 }
  const norm = dailyNorm(year, month)
  return {
    year,
    month,
    daysInMonth: norm.length,
    monthToken: 'month-token',
    projects: [project],
    absenceTypes: [],
    entries: [],
    absences: [],
    approval: null,
    employeeDeadline: `${year + (month === 12 ? 1 : 0)}-${String(month === 12 ? 1 : month + 1).padStart(2, '0')}-05`,
    managerDeadline: `${year + (month === 12 ? 1 : 0)}-${String(month === 12 ? 1 : month + 1).padStart(2, '0')}-10`,
    workTime: [],
    dailyNorm: norm,
    rowPreferences: { configured: true, projects: [project], absenceTypes: [] },
    catalogs: { projects: [project], absenceTypes: [] },
    boundaryWorkTime: [],
    fullDayNormAtMonthEnd: 7.4,
    consumptionBasis: [],
    minimumRest: [],
    days: norm.map(({ date, hours }) => ({
      date, plannedHours: hours, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null,
    })),
  } as SkemaMonthData
}

export class FakeServer {
  readonly seen: Seen[] = []
  /** Requests nothing here expects: the test fails with each one's method and path. */
  readonly unexpected: string[] = []
  /** Decides the fate of a request as it arrives; the first rule that answers wins. */
  private readonly rules: Array<(req: Seen) => Decision | undefined> = []
  /** When set, issued logins are timed from this tab's clock (a test that moves the clock). */
  clockPage: Page | null = null
  loginLifetimeSec = 8 * 3600
  /** The month the calendar read answers as "today"; the real Copenhagen day unless set. */
  today = copenhagenToday()
  private counter = 0

  constructor(private readonly context: BrowserContext) {}

  /** A rule decides some requests; later rules are tried first, so a test overrides the default. */
  rule(rule: (req: Seen) => Decision | undefined): void {
    this.rules.unshift(rule)
  }

  /** Every request whose path equals `path` (or matches the pattern), in the order it arrived. */
  all(method: string, path: string | RegExp): Seen[] {
    return this.seen.filter(r => r.method === method && (typeof path === 'string' ? r.path === path : path.test(r.path)))
  }

  saves(employeeId = DORTE): Seen[] {
    return this.all('POST', `/api/skema/${employeeId}/save`)
  }

  logins(): Seen[] {
    return this.all('POST', '/api/auth/login')
  }

  /** Waits (with the test's own timeout) until a request matching the filter has arrived. */
  async until(find: () => Seen | undefined, what: string, timeout = 15_000): Promise<Seen> {
    await expect.poll(() => find() !== undefined, { message: what, timeout }).toBe(true)
    return find()!
  }

  private async now(): Promise<number> {
    if (this.clockPage) {
      try {
        return await this.clockPage.evaluate(() => Date.now())
      } catch {
        /* the page is going away: use the real clock */
      }
    }
    return Date.now()
  }

  private async body(seen: Seen, route: Route, status: number, data: unknown): Promise<void> {
    seen.answered = status
    await route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(data) })
  }

  private defaultAnswer(seen: Seen): { status: number; data: unknown } | null {
    const { method, path } = seen
    if (method === 'GET' && path === '/api/calendar/today') return { status: 200, data: { today: this.today, secondsUntilNextMidnight: 40_000 } }
    const month = /^\/api\/skema\/([^/]+)\/month$/.exec(path)
    if (method === 'GET' && month) {
      return { status: 200, data: fakeMonth(Number(seen.query.get('year')), Number(seen.query.get('month'))) }
    }
    if (method === 'GET' && /^\/api\/balance\/[^/]+\/summary$/.test(path)) return { status: 200, data: {} }
    if (method === 'GET' && /^\/api\/compliance\//.test(path)) {
      return { status: 200, data: { ruleId: 'EU_WTD', employeeId: path.split('/')[3], success: true, violations: [], warnings: [] } }
    }
    if (method === 'POST' && /^\/api\/skema\/[^/]+\/save$/.test(path)) return { status: 200, data: {} }
    if (method === 'GET' && /^\/api\/admin\/employees\/[^/]+\/employment-end-date$/.test(path)) {
      return { status: 200, data: { employeeId: path.split('/')[4], employmentEndDate: null } }
    }
    if (method === 'GET' && /^\/api\/admin\/(employees|users|employee-profiles)\//.test(path)) return { status: 404, data: {} }
    return null
  }

  /** Answers a held login request with a fresh login for `username`, timed from the page's clock. */
  async grantLogin(req: Seen, username: string): Promise<ReturnType<typeof makeToken>> {
    const made = makeToken(username, await this.now(), this.loginLifetimeSec)
    await req.settle(200, made)
    return made
  }

  async install(): Promise<void> {
    await this.context.route('**/api/**', async route => {
      const request: Request = route.request()
      const url = new URL(request.url())
      const raw = request.postData()
      let parsed: unknown = null
      try { parsed = raw ? JSON.parse(raw) : null } catch { parsed = raw }
      let page: Page | null = null
      try { page = request.frame().page() } catch { page = null }
      const seen: Seen = {
        id: ++this.counter,
        method: request.method(),
        path: url.pathname,
        query: url.searchParams,
        body: parsed,
        authorization: request.headers()['authorization'] ?? null,
        page,
        answered: null,
        settle: async (answer, data) => {
          try {
            if (answer === 'network') await route.abort('failed')
            else await this.body(seen, route, answer, data ?? {})
            seen.answered = answer
            return null
          } catch (e) {
            return String(e)
          }
        },
      }
      this.seen.push(seen)

      let decision: Decision | undefined
      for (const r of this.rules) {
        decision = r(seen)
        if (decision !== undefined) break
      }
      if (decision === 'hold') return
      if (decision !== undefined) {
        const body = decision === 422
          ? { error: 'absence_type_not_eligible', absenceType: PROJECT_CODE, date: '2026-01-01', message: 'Kan ikke gemmes.' }
          : { error: 'test' }
        await seen.settle(decision, decision === 200 ? {} : body)
        return
      }

      if (seen.method === 'POST' && seen.path === '/api/auth/login') {
        const username = (parsed as { username?: string } | null)?.username ?? ''
        if (!cast.people.some(p => p.username === username)) return void (await this.body(seen, route, 401, { error: 'unknown' }))
        const made = makeToken(username, await this.now(), this.loginLifetimeSec)
        return void (await this.body(seen, route, 200, made))
      }
      const answer = this.defaultAnswer(seen)
      if (answer) return void (await this.body(seen, route, answer.status, answer.data))
      this.unexpected.push(`${seen.method} ${seen.path}`)
      await this.body(seen, route, 501, { error: 'unexpected request' })
    })
  }
}

/** `server` plays the backend for the test's context and fails the test on an unexpected request. */
export const test = base.extend<{ server: FakeServer }>({
  server: async ({ context }, use) => {
    const server = new FakeServer(context)
    await server.install()
    await use(server)
    expect(server.unexpected, 'requests the fake server did not expect').toEqual([])
  },
})

export { expect }

/** What a test needs to know to type and to read the strip. */
export const strip = (page: Page) => page.getByRole('region', { name: 'Testpanel' })
