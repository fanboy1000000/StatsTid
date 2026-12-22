// The blank page's login: the tab lock first, the old login gone before the new one is asked for,
// and the stored login in the shape AuthContext writes. Kind N (S151, points 5.4-5.5, PC-14).
// Red conditions: each case goes red under its own named mutation (BL-1, BL-2, BL-3 in the
// TASK-15114 report), never by reverting the file.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { runBlankPage } from '../blank'
import { acquireTabLock } from '../tabLock'
import { SECOND_TAB } from '../texts'
import { createFakeLocks } from './helpers'

let originalFetch: typeof fetch
let fetchStub: ReturnType<typeof vi.fn>
const go = vi.fn<(url: string) => void>()

function loginAnswer(status: number, body?: unknown) {
  return new Response(body === undefined ? null : JSON.stringify(body), { status })
}

beforeEach(() => {
  originalFetch = window.fetch
  fetchStub = vi.fn()
  window.fetch = fetchStub as unknown as typeof fetch
  go.mockReset()
  localStorage.clear()
  history.replaceState({}, '', '/__test/?user=demo_styx1_0025&year=2026&month=10')
})

afterEach(() => {
  window.fetch = originalFetch
})

describe('the blank page', () => {
  it('takes the tab lock before it logs in: a refused lock sends nothing and keeps the stored login', async () => {
    const locks = createFakeLocks()
    const other = await acquireTabLock(locks)
    localStorage.setItem('statstid_token', 'old')
    await runBlankPage(locks, go)
    expect(fetchStub).not.toHaveBeenCalled()
    expect(localStorage.getItem('statstid_token')).toBe('old')
    expect(document.body.textContent).toContain(SECOND_TAB)
    expect(go).not.toHaveBeenCalled()
    await other.release()
  })

  it('refuses a person who is not a demo person: says so, sends nothing and keeps the stored login', async () => {
    history.replaceState({}, '', '/__test/?user=emp001')
    localStorage.setItem('statstid_token', 'old')
    await runBlankPage(createFakeLocks(), go)
    expect(fetchStub).not.toHaveBeenCalled()
    expect(localStorage.getItem('statstid_token')).toBe('old')
    expect(document.body.textContent).toContain('kun demobrugere kan vælges')
    expect(go).not.toHaveBeenCalled()
  })

  it('removes the stored login before it asks for the new one, and a failed login leaves nobody logged in', async () => {
    localStorage.setItem('statstid_token', 'old')
    localStorage.setItem('statstid_user', '{"employeeId":"x","role":"Employee"}')
    let tokenAtLogin: string | null = 'unset'
    fetchStub.mockImplementation(async () => {
      tokenAtLogin = localStorage.getItem('statstid_token')
      return loginAnswer(401)
    })
    await runBlankPage(createFakeLocks(), go)
    expect(tokenAtLogin).toBeNull()
    expect(localStorage.getItem('statstid_token')).toBeNull()
    expect(localStorage.getItem('statstid_user')).toBeNull()
    expect(go).not.toHaveBeenCalled()
  })

  it("writes the stored login in AuthContext's shape and lands by the answer's role with the month", async () => {
    fetchStub.mockResolvedValue(loginAnswer(200, { token: 'tok', employeeId: 'demo_styx1_0025', role: 'LocalLeader' }))
    await runBlankPage(createFakeLocks(), go)
    expect(localStorage.getItem('statstid_token')).toBe('tok')
    expect(localStorage.getItem('statstid_user')).toBe(JSON.stringify({ employeeId: 'demo_styx1_0025', role: 'LocalLeader' }))
    expect(go).toHaveBeenCalledWith('/godkend/oversigt?year=2026&month=10')
  })
})
