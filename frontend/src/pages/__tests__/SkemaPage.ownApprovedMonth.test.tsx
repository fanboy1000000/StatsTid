// S155 TASK-15509-T — "Genåbn" on one's own month (PLAN-s155 contract K2; REF B1, criterion B-4).
// Skema is always one's own month: the server refuses to reopen one's own approved month for every
// role, so the button is not there. A sent, not yet approved month keeps it, for every role.
//
// Red conditions (S155 RED, on the base 4ce95d22): a leader, HR and a global administrator see
// "Genåbn" on their own approved month ("expect(element).not.toBeInTheDocument()" finds it).
// GUARD (S155 GUARD): the employee's approved month (mutation: show the button to every role), and
// the sent month's button (mutation: take "Genåbn" away from a sent month, or from one role).
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen } from '@testing-library/react'
import { approval, march } from '../../test/skemaMonthFixtures'
import { openMarch, press, startServer, type FakeServer } from '../../test/skemaPageServer'

const who = vi.hoisted(() => ({ role: 'Employee' }))
vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: who.role }, role: who.role, orgId: 'STY01', agreementCode: 'AC' }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

let server: FakeServer
beforeEach(() => { server = startServer(mockFetch) })
afterEach(() => { vi.useRealTimers() })

const ABOVE_EMPLOYEE = ['LocalLeader', 'LocalHR', 'GlobalAdmin']

async function open(role: string, status: 'APPROVED' | 'EMPLOYEE_APPROVED') {
  who.role = role
  server.march = march({ approval: approval(status) })
  await openMarch()
}

describe('S155 RED B-4: no "Genåbn" on one\'s own approved month', () => {
  it.each(ABOVE_EMPLOYEE)('as %s', async (role) => {
    await open(role, 'APPROVED')

    expect(screen.getByText('Godkendt')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Genåbn' })).not.toBeInTheDocument()
  })
})

describe('S155 GUARD B-4: what stays', () => {
  it('an employee sees no button on an approved month', async () => {
    await open('Employee', 'APPROVED')

    expect(screen.getByText('Godkendt')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Genåbn' })).not.toBeInTheDocument()
  })

  it.each(['Employee', ...ABOVE_EMPLOYEE])('%s takes back an own sent month', async (role) => {
    await open(role, 'EMPLOYEE_APPROVED')

    await press('Genåbn')

    expect(server.asked('reopen')).toBe(1)
  })
})
