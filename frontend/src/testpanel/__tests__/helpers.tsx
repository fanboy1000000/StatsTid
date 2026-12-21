// Shared by the panel's vitest cases: a fake lock manager (jsdom has no `navigator.locks`), a
// minimal page that registers a flush with the real registry, and a fake `fetch` whose answers the
// test gives by hand.
import { useEffect, useState, useSyncExternalStore } from 'react'
import {
  isPageLocked,
  registerPageSaves,
  subscribePageSaves,
  type SaveOutcome,
  type SaveReport,
} from '../../lib/pageSaves'

/** One lock name held at a time; `ifAvailable` answers `null` while it is held. */
export function createFakeLocks(): Pick<LockManager, 'request'> {
  const held = new Set<string>()
  const request = async (name: string, options: { ifAvailable?: boolean }, callback: (lock: unknown) => Promise<unknown>) => {
    if (held.has(name)) {
      if (options.ifAvailable) return callback(null)
      throw new Error('a queued lock request is not modelled')
    }
    held.add(name)
    try {
      return await callback({ name })
    } finally {
      held.delete(name)
    }
  }
  return { request } as unknown as Pick<LockManager, 'request'>
}

export type Flush = () => Promise<SaveOutcome | SaveReport>

/** The month grid in miniature: registers its flush and disables its input while any holder holds. */
export function MinimalPage({ flush }: { flush: Flush }) {
  const locked = useSyncExternalStore(subscribePageSaves, isPageLocked)
  const [value, setValue] = useState('')
  useEffect(() => registerPageSaves(flush), [flush])
  return <input aria-label="Timer" value={value} disabled={locked} onChange={e => setValue(e.target.value)} />
}

export interface FakeFetch {
  fn: ReturnType<typeof vi.fn>
  /** Answers the oldest request that has no answer yet; returns the response it gave. */
  answer(status: number): Response
  fail(): void
}

/** A `fetch` that answers nothing until the test says so. Install it on `window.fetch` first. */
export function createFakeFetch(): FakeFetch {
  const waiting: Array<{ resolve: (r: Response) => void; reject: (e: Error) => void }> = []
  const fn = vi.fn(() => new Promise<Response>((resolve, reject) => { waiting.push({ resolve, reject }) }))
  return {
    fn,
    answer: status => {
      const res = new Response(null, { status })
      waiting.shift()!.resolve(res)
      return res
    },
    fail: () => waiting.shift()!.reject(new TypeError('network error')),
  }
}
