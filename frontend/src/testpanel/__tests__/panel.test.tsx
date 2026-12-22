// The strip's own rules: who is shown, and when the leader and "back" buttons exist.
// Kind N (S151 point 3); mutations named in the report (TASK-15114).
// Red conditions: each case goes red under its own named mutation (P-a, P-b, P-c in the TASK-15114
// report), never by reverting the file.
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Panel } from '../Panel'
import type { RequestRecorder } from '../requestRecord'
import { CAME_FROM_KEY, createSwitcher } from '../switcher'
import { BACK_TO_EMPLOYEE, SWITCH_TO_LEADER } from '../texts'

const recorder = {
  entries: () => [],
  month: () => null,
  subscribe: () => () => {},
  settle: () => {},
  remove: () => {},
} satisfies RequestRecorder

function loginAs(sub: string) {
  localStorage.setItem('statstid_token', `h.${btoa(JSON.stringify({ sub }))}.s`)
}

beforeEach(() => {
  vi.useFakeTimers()
  localStorage.clear()
  sessionStorage.clear()
})

afterEach(() => {
  cleanup()
  vi.useRealTimers()
})

describe('the strip', () => {
  it('shows the cast name, and "Skift til min leder" only when the cast names a leader', () => {
    loginAs('demo_styx1_1986')
    render(<Panel switcher={createSwitcher(recorder, vi.fn())} />)
    expect(screen.getByText(/Dorte Bruun/, { selector: 'span' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: SWITCH_TO_LEADER })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: BACK_TO_EMPLOYEE })).toBeNull()
    cleanup()

    loginAs('demo_styx1_0025')
    render(<Panel switcher={createSwitcher(recorder, vi.fn())} />)
    expect(screen.queryByRole('button', { name: SWITCH_TO_LEADER })).toBeNull()
  })

  it('"Skift til min leder" remembers the employee, and "Tilbage til medarbejderen" returns to them', async () => {
    loginAs('demo_styx1_1986')
    const navigate = vi.fn()
    render(<Panel switcher={createSwitcher(recorder, navigate)} />)
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: SWITCH_TO_LEADER })) })
    await act(async () => { await vi.advanceTimersByTimeAsync(1500) })
    expect(navigate.mock.calls[0][0]).toContain('user=demo_styx1_0025')
    expect(sessionStorage.getItem(CAME_FROM_KEY)).toBe('demo_styx1_1986')
    cleanup()

    // The next page load: the leader is logged in and the panel remembers the employee.
    loginAs('demo_styx1_0025')
    const back = vi.fn()
    render(<Panel switcher={createSwitcher(recorder, back)} />)
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: BACK_TO_EMPLOYEE })) })
    await act(async () => { await vi.advanceTimersByTimeAsync(1500) })
    expect(back.mock.calls[0][0]).toContain('user=demo_styx1_1986')
    expect(sessionStorage.getItem(CAME_FROM_KEY)).toBeNull()
  })

  it('a user typed into "Anden demobruger" is switched to as typed', async () => {
    const navigate = vi.fn()
    render(<Panel switcher={createSwitcher(recorder, navigate)} />)
    fireEvent.change(screen.getByLabelText('Anden demobruger'), { target: { value: ' demo_styx1_0007 ' } })
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Skift til anden demobruger' })) })
    await act(async () => { await vi.advanceTimersByTimeAsync(1500) })
    expect(navigate.mock.calls[0][0]).toContain('user=demo_styx1_0007')
  })

  it.each(['emp001', 'ADM001', 'demo_styx1_0007x', 'xdemo_admin'])(
    '"Anden demobruger" refuses %s, says why and does not switch',
    async name => {
      const navigate = vi.fn()
      render(<Panel switcher={createSwitcher(recorder, navigate)} />)
      fireEvent.change(screen.getByLabelText('Anden demobruger'), { target: { value: name } })
      await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Skift til anden demobruger' })) })
      await act(async () => { await vi.advanceTimersByTimeAsync(1500) })
      expect(navigate).not.toHaveBeenCalled()
      expect(screen.queryByText(/Skifter bruger/)).toBeNull()
      expect(screen.getByRole('alert')).toHaveTextContent('kun demobrugere kan vælges')
    },
  )

  it('"Anden demobruger" takes demo_admin, and typing again clears the refusal', async () => {
    const navigate = vi.fn()
    render(<Panel switcher={createSwitcher(recorder, navigate)} />)
    const field = screen.getByLabelText('Anden demobruger')
    fireEvent.change(field, { target: { value: 'emp001' } })
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Skift til anden demobruger' })) })
    fireEvent.change(field, { target: { value: 'demo_admin' } })
    expect(screen.queryByRole('alert')).toBeNull()
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Skift til anden demobruger' })) })
    await act(async () => { await vi.advanceTimersByTimeAsync(1500) })
    expect(navigate.mock.calls[0][0]).toContain('user=demo_admin')
  })
})
