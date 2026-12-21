// One tab at a time (Web Locks), through a fake lock manager. Kind N (AC-2 of S151).
// Red conditions: each case goes red under its own named mutation (MN-3, M-9, T-a in the TASK-15114
// report), never by reverting the file.
import { act, cleanup, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { startPanel, type StartedPanel } from '../start'
import { acquireTabLock } from '../tabLock'
import { SECOND_TAB } from '../texts'
import { createFakeLocks } from './helpers'

const started: StartedPanel[] = []

afterEach(() => {
  for (const s of started.splice(0)) s.stop()
  cleanup()
})

async function start(startApp: () => void, locks: ReturnType<typeof createFakeLocks>) {
  let panel!: StartedPanel
  await act(async () => { panel = await startPanel(startApp, locks) })
  started.push(panel)
  return panel
}

describe('the tab lock', () => {
  it('the tab lock refuses a second holder and is free again when its holder ends', async () => {
    const locks = createFakeLocks()
    const first = await acquireTabLock(locks)
    expect(first.granted).toBe(true)
    expect((await acquireTabLock(locks)).granted).toBe(false)
    await first.release()
    const third = await acquireTabLock(locks)
    expect(third.granted).toBe(true)
    await third.release()
  })

  it('without Web Locks the tab cannot prove it is alone: not granted', async () => {
    expect((await acquireTabLock(undefined)).granted).toBe(false)
  })
})

describe('a second tab', () => {
  it('a second tab: the app is not started and the notice shows', async () => {
    const locks = createFakeLocks()
    const firstApp = vi.fn()
    const secondApp = vi.fn()
    await start(firstApp, locks)
    expect(firstApp).toHaveBeenCalledTimes(1)
    expect(screen.queryByText(SECOND_TAB)).toBeNull()

    await start(secondApp, locks)
    expect(secondApp).not.toHaveBeenCalled()
    expect(screen.getByText(SECOND_TAB)).toBeInTheDocument()
  })
})
