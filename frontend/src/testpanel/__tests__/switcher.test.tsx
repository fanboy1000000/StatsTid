// The switch (point 5): the product flush first, the quiet time, the stop conditions, cancel.
// Kind N (AC-2, AC-3 of S151): each case is shown red by a named mutation (report TASK-15114).
// The real page-save registry, a minimal registered page, fake timers, the panel's request record
// over a fake `fetch`.
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi, type Mock } from 'vitest'
import { isPageLocked, type SaveOutcome } from '../../lib/pageSaves'
import { Panel } from '../Panel'
import { installRequestRecorder, type RequestRecorder } from '../requestRecord'
import { createSwitcher, type Switcher } from '../switcher'
import { BLANK_PAGE_PATH, STAY, SWITCH_ANYWAY, SWITCH_STOPPED } from '../texts'
import { createFakeFetch, MinimalPage, type FakeFetch } from './helpers'

let originalFetch: typeof fetch
let fake: FakeFetch
let recorder: RequestRecorder
let switcher: Switcher
let navigate: Mock<(url: string) => void>
let flushAnswer: SaveOutcome

const flush = () => Promise.resolve(flushAnswer)

function setup() {
  render(<><MinimalPage flush={flush} /><Panel switcher={switcher} /></>)
}

async function tick(ms: number) {
  await act(async () => { await vi.advanceTimersByTimeAsync(ms) })
}

/** The app sends a save: it stays open until the test answers it. */
function sendWrite() {
  void window.fetch('/api/skema/e1/save', { method: 'POST', headers: { Authorization: 'Bearer a' }, body: '{}' })
}

async function clickSwitch(name: string) {
  await act(async () => { fireEvent.click(screen.getByRole('button', { name })) })
}

beforeEach(() => {
  vi.useFakeTimers()
  originalFetch = window.fetch
  fake = createFakeFetch()
  window.fetch = fake.fn as unknown as typeof fetch
  recorder = installRequestRecorder()
  navigate = vi.fn<(url: string) => void>()
  switcher = createSwitcher(recorder, navigate)
  flushAnswer = 'saved'
  localStorage.clear()
  sessionStorage.clear()
})

afterEach(() => {
  switcher.stay()
  cleanup()
  recorder.remove()
  window.fetch = originalFetch
  vi.useRealTimers()
  expect(isPageLocked()).toBe(false) // every holder released
})

describe('the switch', () => {
  it("typing during the switch's wait changes nothing", async () => {
    // Real timers: user-event and Testing Library wait on timers that vitest's fake ones would stall.
    vi.useRealTimers()
    setup()
    const user = userEvent.setup()
    await clickSwitch('Marianne Jensen')
    const input = screen.getByLabelText('Timer')
    expect(input).toBeDisabled()
    await user.type(input, '5')
    expect(input).toHaveValue('')
  })

  it('the switch waits for 1.5 s since the click', async () => {
    setup()
    await clickSwitch('Marianne Jensen')
    await tick(1499)
    expect(navigate).not.toHaveBeenCalled()
    await tick(1)
    expect(navigate).toHaveBeenCalledTimes(1)
    expect(navigate.mock.calls[0][0]).toBe(`${BLANK_PAGE_PATH}?user=demo_styx1_0025`)
  })

  it('the switch waits for 1.5 s with no write open', async () => {
    setup()
    sendWrite()
    await clickSwitch('Marianne Jensen')
    await tick(3000)
    expect(navigate).not.toHaveBeenCalled() // the write is still open
    await act(async () => { fake.answer(200) })
    await tick(1499)
    expect(navigate).not.toHaveBeenCalled()
    await tick(1)
    expect(navigate).toHaveBeenCalledTimes(1)
  })

  it('cancel restores editing', async () => {
    setup()
    sendWrite()
    await clickSwitch('Marianne Jensen')
    await tick(15000)
    expect(screen.getByLabelText('Timer')).toBeDisabled()
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: STAY })) })
    expect(isPageLocked()).toBe(false)
    expect(screen.getByLabelText('Timer')).toBeEnabled()
    expect(navigate).not.toHaveBeenCalled()
  })

  it('the month of the latest month read goes with the switch', async () => {
    setup()
    void window.fetch('/api/approval/team-overview?year=2026&month=11')
    await act(async () => { fake.answer(200) })
    await clickSwitch('Marianne Jensen')
    await tick(1500)
    expect(navigate.mock.calls[0][0]).toBe(`${BLANK_PAGE_PATH}?user=demo_styx1_0025&year=2026&month=11`)
  })

  describe('the switch calls the product flush before its own guards', () => {
    it('the flush failed and the record is clean: it stops', async () => {
      setup()
      flushAnswer = 'failed'
      await clickSwitch('Marianne Jensen')
      await tick(3000)
      expect(screen.getByText(SWITCH_STOPPED)).toBeInTheDocument()
      expect(navigate).not.toHaveBeenCalled()
    })

    it('the flush saved but a write was refused earlier: it stops', async () => {
      setup()
      sendWrite()
      await act(async () => { fake.answer(422) })
      await clickSwitch('Marianne Jensen')
      await tick(3000)
      expect(screen.getByText(SWITCH_STOPPED)).toBeInTheDocument()
      expect(navigate).not.toHaveBeenCalled()
    })

    it('both are clean: it goes on', async () => {
      setup()
      await clickSwitch('Marianne Jensen')
      await tick(1500)
      expect(navigate).toHaveBeenCalledTimes(1)
    })

    it('"Skift alligevel" leaves after a stop', async () => {
      setup()
      flushAnswer = 'failed'
      await clickSwitch('Marianne Jensen')
      await tick(100)
      await act(async () => { fireEvent.click(screen.getByRole('button', { name: SWITCH_ANYWAY })) })
      expect(navigate).toHaveBeenCalledTimes(1)
    })
  })

  it('a hanging write ends the quiet time: the stop notice shows by 16 s after the click', async () => {
    setup()
    sendWrite() // no answer is ever given
    await clickSwitch('Marianne Jensen')
    await tick(16000)
    expect(screen.getByText(SWITCH_STOPPED)).toBeInTheDocument()
    expect(navigate).not.toHaveBeenCalled()
  })

  it('a failed login request is not a write: the next switch proceeds', async () => {
    setup()
    void window.fetch('/api/auth/login', { method: 'POST', body: '{}' })
    await act(async () => { fake.answer(401) })
    await clickSwitch('Marianne Jensen')
    await tick(1500)
    expect(navigate).toHaveBeenCalledTimes(1)
    expect(screen.queryByText(SWITCH_STOPPED)).toBeNull()
  })
})
