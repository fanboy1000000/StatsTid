// S150 / TASK-15062 fix c1 (R-5a-160 item 5) — the hook's first committed render must not say
// "no exception": it has not asked the server yet. Records every render's state.
import { describe, it, expect, vi } from 'vitest'
import { render, waitFor } from '@testing-library/react'
import { useFlexCapException } from '../useFlexCapException'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
vi.stubGlobal('localStorage', { getItem: () => 'test-token', setItem: () => {}, removeItem: () => {} })

describe('useFlexCapException - the first render', () => {
  it('is loading before the read starts, then settles to no exception', async () => {
    mockFetch.mockResolvedValue({
      ok: true, status: 200, headers: new Headers(),
      json: async () => [], text: async () => '[]',
    })
    const frames: { loading: boolean; active: unknown }[] = []
    function Probe() {
      const { loading, active } = useFlexCapException('emp001', 2026, 3)
      frames.push({ loading, active })
      return null
    }
    render(<Probe />)
    expect(frames[0]).toEqual({ loading: true, active: null })
    await waitFor(() => expect(frames[frames.length - 1].loading).toBe(false))
  })
})
