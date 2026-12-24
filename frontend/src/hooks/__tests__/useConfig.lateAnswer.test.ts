// Ruling 84: a profile read that is answered after a newer one changes nothing.
import { describe, it, expect, vi, afterEach } from 'vitest'
import { act, renderHook } from '@testing-library/react'
import { useCurrentProfile, useProfileHistory } from '../useConfig'

const answer = (body: unknown) => ({
  ok: true, status: 200, headers: new Headers(),
  json: async () => body, text: async () => JSON.stringify(body),
})

/** Keeps every read unanswered; `reads[i](body)` answers the i-th. */
function heldFetch() {
  const reads: Array<(body: unknown) => Promise<void>> = []
  vi.stubGlobal('fetch', vi.fn(() => new Promise(resolve => {
    reads.push(body => act(async () => {
      resolve(answer(body))
      await new Promise(done => setTimeout(done, 0))
    }))
  })))
  return reads
}

afterEach(() => vi.unstubAllGlobals())

describe('the profile reads drop a late answer', () => {
  it('[S156 RED] useCurrentProfile: the first read, answered last, changes nothing', async () => {
    const reads = heldFetch()
    const { result, rerender } = renderHook(v => useCurrentProfile('ORG1', 'AC', v), { initialProps: 'OK24' })
    rerender('OK26')
    expect(reads).toHaveLength(2)
    await reads[1]({ okVersion: 'OK26', version: 2 })
    await reads[0]({ okVersion: 'OK24', version: 1 })
    expect(result.current.profile?.okVersion).toBe('OK26')
    expect(result.current.version).toBe(2)
    expect(result.current.loading).toBe(false)
  })

  it('[S156 RED] useProfileHistory: the first read, answered last, changes nothing', async () => {
    const reads = heldFetch()
    const { result, rerender } = renderHook(v => useProfileHistory('ORG1', 'AC', v), { initialProps: 'OK24' })
    rerender('OK26')
    expect(reads).toHaveLength(2)
    await reads[1]([{ okVersion: 'OK26' }])
    await reads[0]([{ okVersion: 'OK24' }])
    expect(result.current.history.map(row => row.okVersion)).toEqual(['OK26'])
    expect(result.current.loading).toBe(false)
  })
})
