// The request record: what it notes, what counts as a write, the panel's own requests, removal.
// Kind N (PC-1, PC-10, PC-15 of S151); each case has a named mutation in the report (TASK-15114).
// Red conditions: each case goes red under its own named mutation (MN-5, R-a … R-e, L-a in the
// TASK-15114 report), never by reverting the file.
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { installRequestRecorder, ownFetch, type RequestRecorder } from '../requestRecord'
import { landingPath } from '../landing'
import { createFakeFetch, type FakeFetch } from './helpers'

let originalFetch: typeof fetch
let fake: FakeFetch
let recorder: RequestRecorder

beforeEach(() => {
  originalFetch = window.fetch
  fake = createFakeFetch()
  window.fetch = fake.fn as unknown as typeof fetch
  recorder = installRequestRecorder()
})

afterEach(() => {
  recorder.remove()
  window.fetch = originalFetch
})

describe('the request record', () => {
  it('notes method, path, the login carried and how it ended; a write is any non-GET except the login', async () => {
    const save = window.fetch('/api/skema/e1/save?x=1', { method: 'POST', headers: { Authorization: 'Bearer abc' } })
    const read = window.fetch('/api/calendar')
    const login = window.fetch('/api/auth/login', { method: 'POST' })
    const [first, second, third] = recorder.entries()
    expect(first).toMatchObject({ method: 'POST', path: '/api/skema/e1/save', authorization: 'Bearer abc', isWrite: true, outcome: 'open' })
    expect(second).toMatchObject({ method: 'GET', isWrite: false, authorization: null })
    expect(third).toMatchObject({ method: 'POST', path: '/api/auth/login', isWrite: false })
    fake.answer(500)
    fake.answer(200)
    fake.fail()
    await Promise.all([save, read])
    await expect(login).rejects.toThrow('network error')
    expect(recorder.entries().map(e => e.outcome)).toEqual(['failed', 'ok', 'failed'])
    expect(first.status).toBe(500)
    expect(third.status).toBeNull()
  })

  it('hands the answer back unchanged', async () => {
    const pending = window.fetch('/api/calendar')
    const given = fake.answer(200)
    expect(await pending).toBe(given)
  })

  it("the panel's own requests are not recorded", async () => {
    const own = ownFetch('/api/auth/login', { method: 'POST' })
    expect(fake.fn).toHaveBeenCalledTimes(1)
    expect(recorder.entries()).toHaveLength(0)
    fake.answer(200)
    await own
  })

  it('the latest month comes from the two month reads', async () => {
    expect(recorder.month()).toBeNull()
    void window.fetch('/api/skema/e1/month?year=2026&month=10')
    expect(recorder.month()).toEqual({ year: 2026, month: 10 })
    void window.fetch('/api/approval/team-overview?year=2026&month=11')
    expect(recorder.month()).toEqual({ year: 2026, month: 11 })
    void window.fetch('/api/calendar?year=2020&month=1')
    expect(recorder.month()).toEqual({ year: 2026, month: 11 })
  })

  it('removal puts the earlier fetch back', () => {
    recorder.remove()
    expect(window.fetch).toBe(fake.fn)
    recorder = installRequestRecorder()
  })
})

describe('the blank page lands by the login answer\'s role', () => {
  it.each([
    ['Employee', '/tid/registrering?year=2026&month=10'],
    ['LocalLeader', '/godkend/oversigt?year=2026&month=10'],
    ['LocalHR', '/admin/opfoelgning'],
    ['GlobalAdmin', '/'],
  ])('%s', (role, expected) => {
    expect(landingPath(role, { year: 2026, month: 10 })).toBe(expected)
  })

  it('without a known month the address carries none', () => {
    expect(landingPath('Employee', null)).toBe('/tid/registrering')
  })
})
