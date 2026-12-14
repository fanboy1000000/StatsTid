import { useState, useEffect, useCallback, useRef } from 'react'
import { apiClient, apiFetchWithEtag } from '../lib/api'
import { formatVersionAsIfMatch } from '../lib/etag'
import type { components } from '../lib/api-types'

/**
 * S150 / TASK-15062 — one person's flex cap exception for one month (ADR-043 D6, HRP-029):
 * GET / POST /api/flex-cap-exceptions/{employeeId} and POST …/{exceptionId}/revoke.
 *
 * The server decides who may read, grant and revoke; this hook only asks and reports the status
 * it answered with (the screen words each refusal). Lazy and fault-isolated in the shape of
 * `useAllocationBreakdown`: a failed read sets `error` (it does NOT throw) so the host row still
 * renders. After every write, success or refusal, the read runs again so the screen shows what the
 * server now holds (a 409 / 412 / 404 means what was on screen was stale). The re-read is silent (no loading state), so the action keeps its place and focus.
 */
export type FlexCapExceptionRecord =
  components['schemas']['StatsTid.Backend.Api.Contracts.FlexCapExceptionResponse']

export type FlexCapExceptionWrite = { ok: true } | { ok: false; status: number }

interface UseFlexCapExceptionResult {
  /** The month's ACTIVE exception; null when none (the table holds at most one per person and month). */
  active: FlexCapExceptionRecord | null
  loading: boolean
  error: string | null
  grant: () => Promise<FlexCapExceptionWrite>
  revoke: () => Promise<FlexCapExceptionWrite>
}

export function useFlexCapException(
  employeeId: string,
  year: number,
  month: number,
): UseFlexCapExceptionResult {
  const [active, setActive] = useState<FlexCapExceptionRecord | null>(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const latestRequestId = useRef(0)

  const read = useCallback(async (afterWrite = false) => {
    const requestId = ++latestRequestId.current
    if (!afterWrite) setLoading(true)
    setError(null)
    const res = await apiClient.get('/api/flex-cap-exceptions/{employeeId}', {
      params: { path: { employeeId } },
      query: { year, month },
    })
    // A newer read superseded this one while it was in flight; drop it.
    if (requestId !== latestRequestId.current) return
    if (res.ok && Array.isArray(res.data)) {
      setActive(res.data.find((e) => e.status === 'ACTIVE') ?? null)
    } else {
      setActive(null)
      setError(res.ok ? 'unexpected response' : res.error)
    }
    setLoading(false)
  }, [employeeId, year, month])

  useEffect(() => {
    read(false)
  }, [read])

  const grant = useCallback(async (): Promise<FlexCapExceptionWrite> => {
    const res = await apiClient.post('/api/flex-cap-exceptions/{employeeId}', {
      params: { path: { employeeId } },
      body: { year, month },
    })
    await read(true)
    return res.ok ? { ok: true } : { ok: false, status: res.status }
  }, [employeeId, year, month, read])

  const revoke = useCallback(async (): Promise<FlexCapExceptionWrite> => {
    if (!active) return { ok: false, status: 404 }
    const res = await apiFetchWithEtag('/api/flex-cap-exceptions/{employeeId}/{exceptionId}/revoke', {
      method: 'POST',
      params: { path: { employeeId, exceptionId: active.exceptionId } },
      ifMatch: formatVersionAsIfMatch(active.version),
    })
    await read(true)
    return res.ok ? { ok: true } : { ok: false, status: res.status }
  }, [employeeId, active, read])

  return { active, loading, error, grant, revoke }
}
