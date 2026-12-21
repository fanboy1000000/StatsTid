// QUAL-302 / PC-5 (S151, TASK-15111) — the page-saves registry: a per-holder lock and the
// page's coordinated flush, reachable without React.
//
// KIND N (every case names a module this sprint creates; the red is a named mutation, never a
// revert). MF-9: a release clears the lock outright. Red conditions: the first two cases go red
// (the count is the contract).
import { describe, it, expect, vi } from 'vitest'
import { flushAndLock, isPageLocked, lock, registerPageSaves, worstOutcome } from '../pageSaves'

describe('pageSaves', () => {
  it('two holders, one releases: still locked', () => {
    const a = lock()
    const b = lock()
    a()
    expect(isPageLocked()).toBe(true)
    b()
    expect(isPageLocked()).toBe(false)
  })

  it('a release called twice frees once', () => {
    const a = lock()
    const b = lock()
    a()
    a()
    expect(isPageLocked()).toBe(true)
    b()
    expect(isPageLocked()).toBe(false)
  })

  it('nothing registered: lock() sends nothing and flushAndLock() answers saved; its holder counts until released', async () => {
    const release = lock()
    release()
    const { outcome, release: release2 } = await flushAndLock()
    expect(outcome).toBe('saved')
    expect(isPageLocked()).toBe(true)
    release2()
    expect(isPageLocked()).toBe(false)
  })

  it('a page registering while a holder holds is locked, and stays so until the release', () => {
    const release = lock() // nothing registered yet
    const unregister = registerPageSaves(async () => 'saved')
    expect(isPageLocked()).toBe(true)
    release()
    expect(isPageLocked()).toBe(false)
    unregister()
  })

  it('flushAndLock() runs the registered flush, answers its outcome and keeps the lock until the release', async () => {
    const flush = vi.fn(async () => 'refused' as const)
    const unregister = registerPageSaves(flush)
    const { outcome, release } = await flushAndLock()
    expect(flush).toHaveBeenCalledTimes(1)
    expect(outcome).toBe('refused')
    expect(isPageLocked()).toBe(true)
    release()
    unregister()
    expect(isPageLocked()).toBe(false)
  })

  // TASK-15117 item 4. KIND R (a bare outcome from a flush keeps its meaning). Red conditions:
  // a refused/failed flush reports no kind, or a saved one reports `save`. Mutation (named): the
  // bare-outcome fallback answers `kinds: []` always.
  it('a flush answering a bare outcome: refused and a throw name `save`, saved names nothing', async () => {
    for (const [answer, outcome, kinds] of [['refused', 'refused', ['save']], ['saved', 'saved', []]] as const) {
      const unregister = registerPageSaves(async () => answer)
      const r = await flushAndLock()
      expect({ outcome: r.outcome, kinds: r.kinds }).toEqual({ outcome, kinds })
      r.release()
      unregister()
    }
    const unregister = registerPageSaves(async () => { throw new Error('x') })
    const r = await flushAndLock()
    expect({ outcome: r.outcome, kinds: r.kinds }).toEqual({ outcome: 'failed', kinds: ['save'] })
    r.release()
    unregister()
  })

  it('an unregistered page is no longer flushed', async () => {
    const flush = vi.fn(async () => 'failed' as const)
    registerPageSaves(flush)()
    const { outcome, release } = await flushAndLock()
    expect(flush).not.toHaveBeenCalled()
    expect(outcome).toBe('saved')
    release()
  })

  it('the worst outcome wins: failed over refused over saved', () => {
    expect(worstOutcome([])).toBe('saved')
    expect(worstOutcome(['saved', 'refused'])).toBe('refused')
    expect(worstOutcome(['refused', 'failed', 'saved'])).toBe('failed')
  })
})
