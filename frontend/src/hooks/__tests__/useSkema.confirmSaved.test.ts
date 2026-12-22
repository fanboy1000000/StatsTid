// `confirmSaved` (QUAL-312): a read that shows the days stored takes their save-failure message, and
// only theirs.
import { describe, it, expect, vi } from 'vitest'
import { renderHook, act } from '@testing-library/react'
import { useSkema } from '../useSkema'

vi.stubGlobal('fetch', vi.fn(() => new Promise(() => {})))

describe('confirmSaved', () => {
  it('leaves a save message that names no day', () => {
    const { result } = renderHook(() => useSkema('emp001', 2026, 3))
    act(() => result.current.reportActionError({ kind: 'save', message: 'm', year: 2026, month: 3, uncertain: true }))
    act(() => result.current.confirmSaved(2026, 3, ['2026-03-10']))
    expect(result.current.actionError).not.toBeNull()
  })

  it('takes a save message whose days are all confirmed', () => {
    const { result } = renderHook(() => useSkema('emp001', 2026, 3))
    act(() => result.current.reportActionError({ kind: 'save', message: 'm', year: 2026, month: 3, dates: ['2026-03-10'] }))
    act(() => result.current.confirmSaved(2026, 3, ['2026-03-10']))
    expect(result.current.actionError).toBeNull()
  })
})
