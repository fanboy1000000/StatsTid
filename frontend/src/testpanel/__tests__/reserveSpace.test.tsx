// The strip's reservation of the window's bottom: its measured height is published on <html> as a
// variable and an attribute while it is mounted (panel.module.css reads them), follows a size
// change, and is gone when the panel unmounts. The browser case in
// e2e-testpanel/own-answers/ac1-strip.spec.ts shows the effect on a real page.
// KIND N (the hook is TASK-15118's). Red conditions, two named mutations in Panel.tsx's
// `useReserveSpace`: A, the ResizeObserver is not created (the "follows a size change" case goes
// red); B, the cleanup's `root.removeAttribute(RESERVED_ATTR)` is removed (the "gone after
// unmount" case goes red).
import { act, cleanup, render } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Panel } from '../Panel'
import type { RequestRecorder } from '../requestRecord'
import { createSwitcher } from '../switcher'

const recorder = {
  entries: () => [],
  month: () => null,
  subscribe: () => () => {},
  settle: () => {},
  remove: () => {},
} satisfies RequestRecorder

let height = 0
const jsdomOffsetHeight = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'offsetHeight')!
let report: (() => void) | null = null
const html = document.documentElement

beforeEach(() => {
  height = 147
  report = null
  vi.stubGlobal('ResizeObserver', class {
    constructor(cb: () => void) { report = cb }
    observe() {}
    unobserve() {}
    disconnect() { report = null }
  })
  Object.defineProperty(HTMLElement.prototype, 'offsetHeight', { configurable: true, get: () => height })
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
  Object.defineProperty(HTMLElement.prototype, 'offsetHeight', jsdomOffsetHeight)
})

describe('the strip reserves its height', () => {
  it('sets the variable and the attribute on mount, follows a size change, and removes both on unmount', () => {
    const { unmount } = render(<Panel switcher={createSwitcher(recorder, vi.fn())} />)
    expect(html.getAttribute('data-testpanel-reserved')).toBe('')
    expect(html.style.getPropertyValue('--testpanel-strip-height')).toBe('147px')

    height = 190
    act(() => report?.())
    expect(html.style.getPropertyValue('--testpanel-strip-height')).toBe('190px')

    unmount()
    expect(html.hasAttribute('data-testpanel-reserved')).toBe(false)
    expect(html.style.getPropertyValue('--testpanel-strip-height')).toBe('')
  })
})
