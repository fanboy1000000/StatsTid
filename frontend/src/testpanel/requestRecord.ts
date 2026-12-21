// The request record: a wrapper around `window.fetch` that notes every app request (method,
// address, the login it carried, how it ended) and changes nothing about a request or its answer.
// It can be installed on its own over whatever `fetch` is current, and removed again.
//
// The panel's own requests (the blank page's login, the login renewal) go through `ownFetch`,
// which reaches the `fetch` that was current at install time, so they are never recorded.
//
// The login a request carried stays in memory: it is a credential, never written to storage, the
// console or the strip.

export type RequestOutcome = 'open' | 'ok' | 'failed'

export interface RequestEntry {
  id: number
  method: string
  /** The path without its query. */
  path: string
  /** The login the request carried (its `Authorization` header), or null. Memory only. */
  authorization: string | null
  /** PC-15: every request that is not a GET, except the login request. */
  isWrite: boolean
  /** `ok` for a 2xx answer; `failed` for any other answer or a network error. */
  outcome: RequestOutcome
  status: number | null
  sentAt: number
  endedAt: number | null
}

export interface RecordedMonth {
  year: number
  month: number
}

export interface RequestRecorder {
  entries(): readonly RequestEntry[]
  /** The latest `year`/`month` of a month read the app sent, or null when it sent none. */
  month(): RecordedMonth | null
  subscribe(listener: () => void): () => void
  /** Sets how an entry ended: a status, or null for a network error. May be called again on an
      entry that has ended (a request sent again counts by its final outcome). */
  settle(entry: RequestEntry, status: number | null): void
  /** Restores the `fetch` that was current at install, if this wrapper is still the current one. */
  remove(): void
}

const LOGIN_PATH = '/api/auth/login'
const MONTH_READ = /^\/api\/skema\/[^/]+\/month$/
const TEAM_OVERVIEW_READ = '/api/approval/team-overview'

let underlying: typeof fetch | null = null

/** The panel's own request: never recorded. */
export function ownFetch(input: RequestInfo | URL, init?: RequestInit): Promise<Response> {
  return (underlying ?? window.fetch.bind(window))(input, init)
}

function describe(input: RequestInfo | URL, init?: RequestInit) {
  const isRequest = typeof Request !== 'undefined' && input instanceof Request
  const method = (init?.method ?? (isRequest ? input.method : 'GET')).toUpperCase()
  const raw = isRequest ? input.url : String(input)
  const url = new URL(raw, window.location.origin)
  const authorization = new Headers(init?.headers ?? (isRequest ? input.headers : undefined)).get('Authorization')
  return { method, url, authorization }
}

function readMonth(url: URL): RecordedMonth | null {
  if (!MONTH_READ.test(url.pathname) && url.pathname !== TEAM_OVERVIEW_READ) return null
  const year = Number(url.searchParams.get('year'))
  const month = Number(url.searchParams.get('month'))
  return Number.isInteger(year) && year > 0 && Number.isInteger(month) && month >= 1 && month <= 12
    ? { year, month }
    : null
}

export function installRequestRecorder(): RequestRecorder {
  const previous = window.fetch
  const bound = previous.bind(window)
  const list: RequestEntry[] = []
  const listeners = new Set<() => void>()
  let latestMonth: RecordedMonth | null = null
  let nextId = 1

  const emit = () => { for (const l of [...listeners]) l() }

  const recorder: RequestRecorder = {
    entries: () => list,
    month: () => latestMonth,
    subscribe(listener) {
      listeners.add(listener)
      return () => { listeners.delete(listener) }
    },
    settle(entry, status) {
      entry.status = status
      entry.outcome = status !== null && status >= 200 && status < 300 ? 'ok' : 'failed'
      entry.endedAt = Date.now()
      emit()
    },
    remove() {
      if (window.fetch === wrapped) window.fetch = previous
      if (underlying === bound) underlying = null
    },
  }

  const wrapped: typeof fetch = async (input, init) => {
    let entry: RequestEntry | null = null
    try {
      const { method, url, authorization } = describe(input, init)
      entry = {
        id: nextId++,
        method,
        path: url.pathname,
        authorization,
        isWrite: method !== 'GET' && url.pathname !== LOGIN_PATH,
        outcome: 'open',
        status: null,
        sentAt: Date.now(),
        endedAt: null,
      }
      list.push(entry)
      latestMonth = readMonth(url) ?? latestMonth
      emit()
    } catch {
      // An address or header the record cannot read is sent as it is, unrecorded.
    }
    // The request is seen here at the moment it leaves; its answer comes back below.
    try {
      const res = await bound(input, init)
      if (entry) recorder.settle(entry, res.status)
      return res
    } catch (err) {
      if (entry) recorder.settle(entry, null)
      throw err
    }
  }

  underlying = bound
  window.fetch = wrapped
  return recorder
}
