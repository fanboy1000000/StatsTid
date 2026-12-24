// Ruling 71 (b): the list shows the answer to the last read sent, in whatever order they arrive.
import { describe, it, expect, vi } from 'vitest'
import { act, renderHook, waitFor } from '@testing-library/react'
import { usePositionOverrides } from '../usePositionOverrides'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
vi.stubGlobal('localStorage', { getItem: () => 'test-token', setItem: () => {}, removeItem: () => {} })

const respond = (positionCode: string) => ({
  ok: true,
  status: 200,
  headers: new Headers(),
  json: async () => [{ overrideId: 'o1', positionCode, version: 1 }],
  text: async () => '',
})

describe('[S156] usePositionOverrides — reads answered out of order', () => {
  // [S156 RED] Red conditions: the older answer lands last and replaces the newer one.
  it('[S156 RED] drops an answer older than the last read it sent', async () => {
    const answers: ((value: unknown) => void)[] = []
    mockFetch.mockImplementation(() => new Promise((resolve) => { answers.push(resolve) }))
    const { result } = renderHook(() => usePositionOverrides())
    await waitFor(() => expect(answers).toHaveLength(1))
    act(() => { void result.current.refetch() })
    await waitFor(() => expect(answers).toHaveLength(2))

    await act(async () => { answers[1](respond('NEWER')) })
    await waitFor(() => expect(result.current.data[0]?.positionCode).toBe('NEWER'))
    await act(async () => { answers[0](respond('OLDER')) })

    expect(result.current.data[0].positionCode).toBe('NEWER')
    expect(result.current.loading).toBe(false)
  })
})
