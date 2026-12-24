// A fake server for the person drawer (S156, K6): people with versions, the same refusals a
// stale `If-Match` gets on the real server, and a way to hold, refuse or lose any one answer.
// Every request is recorded with its body. It stands in for `fetch`, so a test sees exactly what
// the screen sends. `personServer.test.ts` tests it.

import { vi } from 'vitest'
import type { ForestMaoNode } from '../../../../hooks/useForest'

export const STY02 = 'STY02'
export const STY03 = 'STY03'
export const VEJL = '000000d0-0000-0000-0000-0000000000a1'
export const DRIFT = '000000d0-0000-0000-0000-0000000000a2'
export const INDKOEB = '000000d0-0000-0000-0000-0000000000b1'

export const UNIT_NAMES: Record<string, string> = { [VEJL]: 'Vejledning', [DRIFT]: 'Drift', [INDKOEB]: 'Indkøb' }

export type RequestKey =
  | 'userGet' | 'user' | 'create'
  | 'profileGet' | 'profile'
  | 'birthDateGet' | 'birthDate'
  | 'hireDateGet' | 'hireDate'
  | 'childSickGet' | 'childSick'
  | 'unit' | 'leaderAdd' | 'leaderRemove'
  | 'roster' | 'forest' | 'search'
  | 'remove' | 'approverAssign' | 'approverRemove'
  | 'lines' | 'reports' | 'vikar' | 'people' | 'other'

export interface ScheduledAgreement {
  effectiveFrom: string
  effectiveTo: string | null
  agreementCode: string
}

export interface ScheduledProfile {
  effectiveFrom: string
  effectiveTo: string | null
  partTimeFraction: number
  position: string | null
  employmentCategory: string | null
}

export interface Person {
  userId: string
  username: string
  displayName: string
  email: string | null
  primaryOrgId: string
  agreementCode: string
  unitId: string | null
  version: number
  hasProfile: boolean
  partTimeFraction: number
  position: string | null
  birthDate: string | null
  employmentStartDate: string | null
  /** The CHILD_SICK row and its OWN version; null when there is no row. */
  childSick: { eligible: boolean; version: number } | null
  leaderOf: string[]
  scheduledAgreement: ScheduledAgreement | null
  scheduledProfile: ScheduledProfile | null
  /** Removed from the person lists (no longer visible to this HR user). */
  hidden: boolean
}

export function makePerson(p: Partial<Person> & { userId: string; displayName: string }): Person {
  return {
    username: p.userId,
    email: `${p.userId}@x.dk`,
    primaryOrgId: STY02,
    agreementCode: 'AC',
    unitId: VEJL,
    version: 5,
    hasProfile: true,
    partTimeFraction: 1,
    position: 'Fuldmægtig',
    birthDate: '1980-02-01',
    employmentStartDate: '2020-01-01',
    childSick: null,
    leaderOf: [],
    scheduledAgreement: null,
    scheduledProfile: null,
    hidden: false,
    ...p,
  }
}

export const anna = (p: Partial<Person> = {}) => makePerson({ userId: 'anna', displayName: 'Anna Andersen', ...p })
export const bo = (p: Partial<Person> = {}) => makePerson({ userId: 'bo', displayName: 'Bo Bondo', version: 3, ...p })

export interface Recorded {
  key: RequestKey
  method: string
  path: string
  body: Record<string, unknown> | null
  ifMatch: string | null
  ifNoneMatch: string | null
}

export interface Rule {
  /** Keep the request unprocessed until `release()` is called. */
  hold?: boolean
  /** Answer this instead; nothing is stored. */
  answer?: { status: number; body?: unknown }
  /** Never answer (the fetch rejects). The write is stored unless `applied` is false. */
  lose?: boolean
  applied?: boolean
}

export interface Handle {
  /** True once a request has been matched by this rule (held, if `hold`). */
  reached: boolean
  release(): void
}

export function forestOf(): ForestMaoNode[] {
  const unit = (unitId: string, organisationId: string) => ({
    unitId, organisationId, parentUnitId: null, type: 'kontor' as const, name: UNIT_NAMES[unitId],
    level: 1, version: 1, directMemberCount: 0, memberCount: 0, children: [],
  })
  const org = (orgId: string, orgName: string, agreementCode: string, units: ReturnType<typeof unit>[]) => ({
    orgId, orgName, orgType: 'ORGANISATION' as const, parentOrgId: 'MIN01', materializedPath: `/MIN01/${orgId}/`,
    agreementCode, okVersion: 'OK24', memberCount: 0, directMemberCount: 0, units,
  })
  return [
    {
      orgId: 'MIN01', orgName: 'Finansministeriet', orgType: 'MAO', parentOrgId: null,
      materializedPath: '/MIN01/', memberCount: 0,
      organisations: [
        org(STY02, 'Statens IT', 'AC', [unit(VEJL, STY02), unit(DRIFT, STY02)]),
        org(STY03, 'Statens Indkøb', 'HK', [unit(INDKOEB, STY03)]),
      ],
    },
  ]
}

export function createPersonServer(...initial: Person[]) {
  const people = new Map<string, Person>((initial.length ? initial : [anna()]).map((p) => [p.userId, p]))
  const requests: Recorded[] = []
  const rules = new Map<RequestKey, { rule: Rule; handle: Handle; gate: Promise<void> }[]>()

  function on(key: RequestKey, rule: Rule): Handle {
    let open!: () => void
    const gate = new Promise<void>((resolve) => (open = resolve))
    const handle: Handle = { reached: false, release: () => open() }
    if (!rule.hold) open()
    rules.set(key, [...(rules.get(key) ?? []), { rule, handle, gate }])
    return handle
  }

  function response(status: number, body: unknown, etag?: string): Response {
    return {
      ok: status >= 200 && status < 300,
      status,
      headers: new Headers(etag ? { ETag: etag } : {}),
      json: async () => body,
      text: async () => (body === undefined ? '' : JSON.stringify(body)),
    } as unknown as Response
  }

  const etagged = <T extends { version: number }>(status: number, body: T) => response(status, body, `"${body.version}"`)

  const versionOf = (header: string | null) => (header === null ? null : Number(header.replace(/"/g, '')))

  /** 428 without a precondition, 412 with an old one, null when it holds. */
  function stale(rec: Recorded, current: number): Response | null {
    const sent = versionOf(rec.ifMatch)
    if (sent === null) return response(428, { error: 'If-Match required' })
    if (sent !== current) return response(412, { error: 'stale version', expectedVersion: sent, actualVersion: current })
    return null
  }

  const userBody = (p: Person) => ({
    userId: p.userId, username: p.username, displayName: p.displayName, email: p.email,
    primaryOrgId: p.primaryOrgId, agreementCode: p.agreementCode, role: 'Employee', isActive: true,
    version: p.version, scheduledAgreementCode: p.scheduledAgreement,
  })

  const profileBody = (p: Person) => ({
    employeeId: p.userId, partTimeFraction: p.partTimeFraction, position: p.position,
    isPartTime: p.partTimeFraction < 1, version: p.version, scheduled: p.scheduledProfile,
  })

  function rosterRow(p: Person) {
    return {
      employeeId: p.userId, displayName: p.displayName, position: p.position, structuralApproverId: null,
      periodStatus: 'OPEN', outgoingVikar: null, isRoot: false, isOrphan: false, unitId: p.unitId,
      unitName: p.unitId ? UNIT_NAMES[p.unitId] : null,
      leaderIds: [...people.values()].filter((q) => p.unitId && q.leaderOf.includes(p.unitId)).map((q) => q.userId),
      primaryReportingLineVersion: null, scheduledChangeFrom: null,
    }
  }

  function classify(method: string, path: string): [RequestKey, string] {
    let m: RegExpMatchArray | null
    if (path === '/api/admin/users' && method === 'POST') return ['create', '']
    if (path === '/api/admin/users/search') return ['people', '']
    if ((m = path.match(/^\/api\/admin\/users\/([^/]+)\/unit$/))) return ['unit', m[1]]
    if ((m = path.match(/^\/api\/admin\/users\/([^/]+)$/))) return [method === 'GET' ? 'userGet' : 'user', m[1]]
    if ((m = path.match(/^\/api\/admin\/employee-profiles\/([^/]+)$/))) return [method === 'GET' ? 'profileGet' : 'profile', m[1]]
    if ((m = path.match(/^\/api\/admin\/employees\/([^/]+)\/birth-date$/))) return [method === 'GET' ? 'birthDateGet' : 'birthDate', m[1]]
    if ((m = path.match(/^\/api\/admin\/employees\/([^/]+)\/employment-start-date$/))) return [method === 'GET' ? 'hireDateGet' : 'hireDate', m[1]]
    if ((m = path.match(/^\/api\/admin\/employees\/([^/]+)\/entitlement-eligibility\/CHILD_SICK$/))) return [method === 'GET' ? 'childSickGet' : 'childSick', m[1]]
    if ((m = path.match(/^\/api\/admin\/units\/([^/]+)\/leaders$/))) return ['leaderAdd', m[1]]
    if ((m = path.match(/^\/api\/admin\/units\/([^/]+)\/leaders\/([^/]+)$/))) return ['leaderRemove', `${m[1]}/${m[2]}`]
    if (path === '/api/admin/units/forest') return ['forest', '']
    if (path === '/api/admin/search') return ['search', '']
    if ((m = path.match(/^\/api\/admin\/reporting-lines\/tree\/([^/]+)\/medarbejdere$/))) return ['roster', m[1]]
    if (path === '/api/admin/reporting-lines' && method === 'POST') return ['approverAssign', '']
    if ((m = path.match(/^\/api\/admin\/reporting-lines\/([^/]+)\/remove$/))) return ['remove', m[1]]
    if ((m = path.match(/^\/api\/admin\/reporting-lines\/([^/]+)\/reports$/))) return ['reports', m[1]]
    if ((m = path.match(/^\/api\/admin\/reporting-lines\/([^/]+)\/vikar$/))) return ['vikar', m[1]]
    if ((m = path.match(/^\/api\/admin\/reporting-lines\/([^/]+)$/))) return [method === 'DELETE' ? 'approverRemove' : 'lines', m[1]]
    return ['other', '']
  }

  function process(rec: Recorded, id: string, query: URLSearchParams): Response {
    const b = rec.body ?? {}
    const p = people.get(id)
    const notFound = () => response(404, { error: 'Not found' })
    switch (rec.key) {
      case 'userGet':
        return p ? etagged(200, userBody(p)) : notFound()
      case 'user': {
        if (!p) return notFound()
        const refused = stale(rec, p.version)
        if (refused) return refused
        if (typeof b.displayName === 'string') p.displayName = b.displayName
        if (typeof b.email === 'string') p.email = b.email.trim() === '' ? null : b.email.trim()
        if (typeof b.agreementCode === 'string') p.agreementCode = b.agreementCode
        if (typeof b.primaryOrgId === 'string' && b.primaryOrgId !== p.primaryOrgId) {
          p.primaryOrgId = b.primaryOrgId
          p.unitId = typeof b.unitId === 'string' ? b.unitId : null
          p.leaderOf = []
        }
        p.version++
        return etagged(200, userBody(p))
      }
      case 'create': {
        const userId = String(b.userId)
        if (people.has(userId) || [...people.values()].some((q) => q.username === b.username)) {
          return response(409, { error: 'A user with this id or username already exists' })
        }
        const created = makePerson({
          userId, username: String(b.username), displayName: String(b.displayName),
          email: typeof b.email === 'string' ? b.email : null, primaryOrgId: String(b.primaryOrgId),
          agreementCode: String(b.agreementCode), unitId: null, version: 1,
        })
        people.set(userId, created)
        return etagged(201, userBody(created))
      }
      case 'profileGet':
        if (!p) return notFound()
        return p.hasProfile
          ? etagged(200, profileBody(p))
          : response(404, {
              error: 'Employee profile not found', canCreate: true, uncoveredSince: '2026-03-16',
              scheduledFrom: null, lastPartTimeFraction: 1, lastPosition: null,
            })
      case 'profile': {
        if (!p) return notFound()
        if (rec.ifNoneMatch === '*') {
          if (p.hasProfile) return response(409, { error: 'Employee profile already exists' })
        } else {
          const refused = stale(rec, p.version)
          if (refused) return refused
        }
        p.hasProfile = true
        p.partTimeFraction = Number(b.partTimeFraction)
        p.position = typeof b.position === 'string' ? b.position : null
        p.version++
        return etagged(200, profileBody(p))
      }
      case 'birthDateGet':
      case 'birthDate':
      case 'hireDateGet':
      case 'hireDate': {
        if (!p) return notFound()
        const birth = rec.key.startsWith('birth')
        if (rec.method === 'PUT') {
          const refused = stale(rec, p.version)
          if (refused) return refused
          if (birth) p.birthDate = (b.birthDate as string | null) ?? null
          else p.employmentStartDate = (b.employmentStartDate as string | null) ?? null
          p.version++
        }
        return etagged(200, birth
          ? { employeeId: id, birthDate: p.birthDate, version: p.version }
          : { employeeId: id, employmentStartDate: p.employmentStartDate, version: p.version })
      }
      case 'childSickGet':
        if (!p) return notFound()
        return p.childSick
          ? etagged(200, { employeeId: id, entitlementType: 'CHILD_SICK', rowExists: true, ...p.childSick })
          : response(200, { employeeId: id, entitlementType: 'CHILD_SICK', eligible: false, rowExists: false })
      case 'childSick': {
        if (!p) return notFound()
        if (rec.ifNoneMatch === '*') {
          if (p.childSick) return response(409, { error: 'Already exists', currentVersion: p.childSick.version })
          p.childSick = { eligible: Boolean(b.eligible), version: 1 }
        } else {
          if (!p.childSick) return response(412, { error: 'stale version' })
          const refused = stale(rec, p.childSick.version)
          if (refused) return refused
          p.childSick = { eligible: Boolean(b.eligible), version: p.childSick.version + 1 }
        }
        return etagged(200, { employeeId: id, entitlementType: 'CHILD_SICK', ...p.childSick })
      }
      case 'unit': {
        if (!p) return notFound()
        const refused = stale(rec, p.version)
        if (refused) return refused
        p.unitId = (b.unitId as string | null) ?? null
        p.leaderOf = []
        p.version++
        return etagged(200, { userId: id, unitId: p.unitId, version: p.version })
      }
      case 'leaderAdd': {
        const q = people.get(String(b.userId))
        if (!q) return notFound()
        q.leaderOf = [...q.leaderOf.filter((u) => u !== id), id]
        return response(200, {})
      }
      case 'leaderRemove': {
        const [unitId, userId] = id.split('/')
        const q = people.get(userId)
        if (!q || !q.leaderOf.includes(unitId)) return notFound()
        q.leaderOf = q.leaderOf.filter((u) => u !== unitId)
        return response(204, undefined)
      }
      case 'forest':
        return response(200, { forest: forestOf() })
      case 'roster':
        return response(200, {
          employees: [...people.values()].filter((q) => q.primaryOrgId === id && !q.hidden).map(rosterRow),
          pendingCountByManager: {}, pendingPastDeadlineCountByManager: {}, nameResolution: {},
        })
      case 'search': {
        const q = (query.get('q') ?? '').toLowerCase()
        const hits = [...people.values()].filter((x) => !x.hidden && x.displayName.toLowerCase().includes(q))
        return response(200, {
          units: [], unitsTotal: 0, peopleTotal: hits.length,
          people: hits.map((x) => ({
            userId: x.userId, displayName: x.displayName, organisationId: x.primaryOrgId,
            unitId: x.unitId, unitName: x.unitId ? UNIT_NAMES[x.unitId] : null, path: [], position: x.position,
          })),
        })
      }
      case 'people':
        return response(200, {
          items: [...people.values()].map((x) => ({ userId: x.userId, displayName: x.displayName, primaryOrgName: 'Statens IT' })),
          total: people.size, limit: 60, offset: 0,
        })
      case 'approverAssign':
        return etagged(201, { ...(b as object), reportingLineId: 'RL1', version: 1 })
      case 'approverRemove':
        return response(204, undefined)
      case 'remove':
        if (!p) return notFound()
        p.hidden = true
        return response(200, {})
      case 'lines':
        return response(200, { active: [], history: [] })
      case 'reports':
        return response(200, [])
      case 'vikar':
        return response(200, { activeVikar: null })
      default:
        if (rec.path.includes('/hr-facts')) {
          return response(200, {
            employeeId: id, asOf: query.get('asOf') ?? '2026-07-16', agreementCode: 'AC',
            allowedOvertimeRegimes: ['CONTRACTUAL', 'DISCRETIONARY', 'NONE'], overtimeRegime: 'NONE',
            onFlexScheme: true, effectiveFrom: '2020-01-01', liveVersion: 1, liveEffectiveFrom: '2020-01-01',
            liveFactsId: '11111111-1111-1111-1111-111111111111',
          }, '"1"')
        }
        return notFound()
    }
  }

  const fetchImpl = vi.fn(async (url: string, init?: RequestInit) => {
    const parsed = new URL(url, 'http://x')
    const method = init?.method ?? 'GET'
    const headers = (init?.headers ?? {}) as Record<string, string>
    const [key, id] = classify(method, parsed.pathname)
    const rec: Recorded = {
      key, method, path: parsed.pathname,
      body: init?.body ? JSON.parse(init.body as string) : null,
      ifMatch: headers['If-Match'] ?? null,
      ifNoneMatch: headers['If-None-Match'] ?? null,
    }
    requests.push(rec)
    const next = rules.get(key)?.shift()
    if (next) {
      next.handle.reached = true
      await next.gate
      const { rule } = next
      if (rule.answer) return response(rule.answer.status, rule.answer.body)
      if (rule.lose) {
        if (rule.applied !== false) process(rec, id, parsed.searchParams)
        throw new TypeError('Failed to fetch')
      }
    }
    return process(rec, id, parsed.searchParams)
  })

  /** Stand in for `fetch` and the stored login. */
  function install() {
    const storage: Record<string, string> = { statstid_token: 't' }
    vi.stubGlobal('fetch', fetchImpl)
    vi.stubGlobal('localStorage', {
      getItem: (k: string) => storage[k] ?? null,
      setItem: (k: string, v: string) => {
        storage[k] = v
      },
      removeItem: (k: string) => {
        delete storage[k]
      },
    })
  }

  return {
    install,
    on,
    fetch: fetchImpl,
    requests,
    person: (id: string) => people.get(id)!,
    has: (id: string) => people.has(id),
    /** Somebody else changes the person: the version moves. */
    touch(id: string, patch: Partial<Person> = {}) {
      const p = people.get(id)!
      Object.assign(p, patch)
      p.version++
    },
    /** The writes, in order. */
    writes: () => requests.filter((r) => r.method !== 'GET'),
    keys: () => requests.filter((r) => r.method !== 'GET').map((r) => r.key),
    of: (key: RequestKey) => requests.filter((r) => r.key === key),
    userAs(id: string) {
      const p = people.get(id)!
      return { ...userBody(p), etag: `"${p.version}"` }
    },
  }
}

export type PersonServer = ReturnType<typeof createPersonServer>
