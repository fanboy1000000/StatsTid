// The fake server the person drawer's tests stand on: it must refuse what the real one refuses,
// and hold, refuse or lose one answer and no other.

import { describe, it, expect, beforeEach } from 'vitest'
import { anna, bo, createPersonServer, VEJL, type PersonServer } from './personServer'

let server: PersonServer
beforeEach(() => {
  server = createPersonServer(anna(), bo())
})

const call = async (path: string, method = 'GET', body?: unknown, headers: Record<string, string> = {}) => {
  const res = await server.fetch(path, { method, headers, body: body ? JSON.stringify(body) : undefined })
  return { status: res.status, etag: res.headers.get('ETag'), json: await res.json().catch(() => null) }
}
const putName = (name: string, version: number) =>
  call('/api/admin/users/anna', 'PUT', { displayName: name }, { 'If-Match': `"${version}"` })

// Mutation: the fake accepts an old version (drop the 412), and these fail.
describe('[S156 GUARD] personServer', () => {
  it('stores a write with the right version, bumps it, and refuses the old one with 412', async () => {
    const first = await putName('Anna B', 5)
    expect(first.status).toBe(200)
    expect(first.etag).toBe('"6"')
    const second = await putName('Anna C', 5)
    expect(second.status).toBe(412)
    expect(server.person('anna').displayName).toBe('Anna B')
  })

  it('shares one version across the person, the profile and the dates', async () => {
    await putName('Anna B', 5)
    const profile = await call('/api/admin/employee-profiles/anna', 'PUT', { partTimeFraction: 0.8, position: null }, { 'If-Match': '"5"' })
    expect(profile.status).toBe(412)
    const birth = await call('/api/admin/employees/anna/birth-date', 'PUT', { birthDate: '1990-01-01' }, { 'If-Match': '"6"' })
    expect(birth.status).toBe(200)
    expect(server.person('anna').version).toBe(7)
  })

  it('keeps its own version for the child sick row, and answers 409 to a second create', async () => {
    const put = (h: Record<string, string>) =>
      call('/api/admin/employees/anna/entitlement-eligibility/CHILD_SICK', 'PUT', { eligible: true }, h)
    expect((await put({ 'If-None-Match': '*' })).status).toBe(200)
    expect((await put({ 'If-None-Match': '*' })).status).toBe(409)
    expect(server.person('anna').version).toBe(5)
  })

  it('records every request with its body', async () => {
    await putName('Anna B', 5)
    expect(server.writes()).toHaveLength(1)
    expect(server.writes()[0]).toMatchObject({ key: 'user', method: 'PUT', body: { displayName: 'Anna B' }, ifMatch: '"5"' })
  })

  it('refuses one answer and stores nothing; the next request goes through', async () => {
    server.on('user', { answer: { status: 422, body: { error: 'no' } } })
    expect((await putName('X', 5)).status).toBe(422)
    expect(server.person('anna').displayName).toBe('Anna Andersen')
    expect((await putName('X', 5)).status).toBe(200)
  })

  it('loses one answer, with the write stored unless told otherwise', async () => {
    server.on('user', { lose: true })
    await expect(putName('X', 5)).rejects.toThrow('Failed to fetch')
    expect(server.person('anna').displayName).toBe('X')
    server.on('user', { lose: true, applied: false })
    await expect(putName('Y', 6)).rejects.toThrow()
    expect(server.person('anna').displayName).toBe('X')
  })

  it('holds one answer until released, and no other', async () => {
    const held = server.on('userGet', { hold: true })
    let done = false
    const slow = call('/api/admin/users/anna').then((r) => {
      done = true
      return r
    })
    expect((await call('/api/admin/users/bo')).status).toBe(200)
    expect(held.reached).toBe(true)
    expect(done).toBe(false)
    held.release()
    expect((await slow).status).toBe(200)
  })

  it('moves a person to the list of the new organisation', async () => {
    await call('/api/admin/users/anna', 'PUT', { primaryOrgId: 'STY03', unitId: null }, { 'If-Match': '"5"' })
    const list = async (org: string) =>
      (await call(`/api/admin/reporting-lines/tree/${org}/medarbejdere`)).json.employees.map((e: { employeeId: string }) => e.employeeId)
    expect(await list('STY02')).toEqual(['bo'])
    expect(await list('STY03')).toEqual(['anna'])
  })

  it('designates and removes a leader; removing one who is gone is 404', async () => {
    await call(`/api/admin/units/${VEJL}/leaders`, 'POST', { userId: 'anna' })
    expect(server.person('anna').leaderOf).toEqual([VEJL])
    const remove = () => call(`/api/admin/units/${VEJL}/leaders/anna`, 'DELETE')
    expect((await remove()).status).toBe(204)
    expect((await remove()).status).toBe(404)
  })
})
