// S156 TASK-15605: the two places where the unit hook's sentence changes. Expected texts come from
// rulings 46, 55 and 61 and contract K3, not from the hook.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { renderHook } from '@testing-library/react'
import { useUnitMutations } from '../useUnitMutations'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
const mockStorage: Record<string, string> = { statstid_token: 'test-token' }
vi.stubGlobal('localStorage', {
  getItem: (k: string) => mockStorage[k] ?? null,
  setItem: (k: string, v: string) => { mockStorage[k] = v },
  removeItem: (k: string) => { delete mockStorage[k] },
})

function refuse(status: number, body: unknown) {
  mockFetch.mockResolvedValue({
    ok: false,
    status,
    headers: new Headers(),
    json: async () => body,
    text: async () => JSON.stringify(body),
  })
}

const hook = () => renderHook(() => useUnitMutations()).result.current

const CLASH =
  'Enheden kan ikke slettes. Under den ligger Drift, og der findes allerede en enhed med det navn et niveau op. Omdøb den ene først.'
const CHANGED = 'Enheden blev ikke slettet, fordi enhederne blev ændret imens. Prøv igen.'
const GONE = 'Enheden findes ikke længere. Genindlæs siden.'
const DUPLICATE = 'Der findes allerede en aktiv enhed med dette navn.'

beforeEach(() => mockFetch.mockReset())

describe('[S156] useUnitMutations — the refusals the page shows', () => {
  // [S156 RED] Red conditions: every 404 reads "Enheden findes ikke længere. Genindlæs siden.".
  it('[S156 RED] removing a leader who is no longer one says so', async () => {
    refuse(404, { error: 'not_found' })
    const result = await hook().removeLeader('u1', 'emp1')
    expect(result).toEqual({ ok: false, status: 404, error: 'Medarbejderen er ikke længere leder af enheden.' })
  })

  // [S156 RED] Red conditions: a delete's 409 reads the create and rename sentence about a duplicate
  // name, not the server's `message`.
  it.each([
    { name: 'a child clashes one level up', unitName: 'Drift' as string | null, message: CLASH },
    { name: 'the clash is gone before the child is looked up', unitName: null, message: CHANGED },
  ])('[S156 RED] deleting a unit shows the server message: $name', async ({ unitName, message }) => {
    refuse(409, { error: 'unit_name_clash', unitName, message })
    const result = await hook().deleteUnit('u1', 3)
    expect(result).toEqual({ ok: false, status: 409, error: message })
  })

  // [S156 GUARD] Mutation: give the new 404 sentence to every 'leader' call, or to every 404.
  it('[S156 GUARD] a 404 elsewhere still says that the unit is gone', async () => {
    refuse(404, { error: 'not_found' })
    expect((await hook().designateLeader('u1', 'emp1')).error).toBe(GONE)
    expect((await hook().deleteUnit('u1', 3)).error).toBe(GONE)
  })

  // [S156 GUARD] Mutation: show the server's text on every 409, not only on delete.
  it('[S156 GUARD] creating a duplicate name keeps the page\'s own sentence', async () => {
    refuse(409, { error: 'Duplicate unit name', message: 'server text' })
    const result = await hook().createUnit({ organisationId: 'STYX1', parentUnitId: null, type: 'direktion', name: 'Drift' })
    expect(result.error).toBe(DUPLICATE)
  })
})
