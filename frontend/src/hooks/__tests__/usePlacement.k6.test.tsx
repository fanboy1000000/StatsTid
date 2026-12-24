// S156 15608-T, contract K6 — requests 6 and 7 (unit, leader) and creation, through `savePlacement`.
//
// Red conditions, on the code before 15608: the users PUT and the profile PUT are sent although
// nothing changed, so the list of writes is longer than expected; the result has no `verdict` and
// no `steps`; a failed step is reported only as an error text.
// The DELETE-404 sentence is 15605's (`useUnitMutations.ts`): that row stays red until 15605 is merged.
// GUARD rows name their mutation.

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent, waitFor, cleanup } from '@testing-library/react'
import { usePlacement, type PlacementArgs, type PlacementResult, type EditPlacementArgs } from '../usePlacement'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import {
  anna,
  createPersonServer,
  VEJL,
  DRIFT,
  INDKOEB,
  STY03,
  type PersonServer,
} from '../../pages/admin/enhedsspor/__tests__/personServer'
import { TODAY, answer, outcomes, liveFor, inputFor } from './saveFixtures'

let server: PersonServer
beforeEach(() => {
  server = createPersonServer(anna())
  server.install()
})
afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

function Harness({ args, onResult }: { args: PlacementArgs; onResult: (r: PlacementResult) => void }) {
  const { savePlacement } = usePlacement()
  return <button onClick={async () => onResult(await savePlacement(args))}>save</button>
}

async function place(args: PlacementArgs): Promise<PlacementResult> {
  let captured: PlacementResult | null = null
  renderWithCalendar(TODAY, <Harness args={args} onResult={(r) => (captured = r)} />)
  fireEvent.click(screen.getByText('save'))
  await waitFor(() => expect(captured).not.toBeNull())
  return captured as unknown as PlacementResult
}

function edit(patch: Partial<EditPlacementArgs> = {}, change: Parameters<typeof inputFor>[1] = {}): EditPlacementArgs {
  return {
    mode: 'edit',
    userId: 'anna',
    editInput: inputFor(server, change),
    live: liveFor(server),
    orgChanged: false,
    targetUnitId: VEJL,
    unitChanged: false,
    designateUnitId: null,
    removeLeaderUnitId: null,
    ...patch,
  }
}

const create = (): PlacementArgs => ({
  mode: 'create',
  createBody: {
    userId: 'ny', username: 'ny', password: 'pw', displayName: 'Ny Person',
    primaryOrgId: 'STY02', agreementCode: 'AC', okVersion: 'OK24',
  },
  targetUnitId: VEJL,
  designateUnitId: VEJL,
})

const PLACEMENT_422 = 'Den valgte placering er ugyldig (enheden er slettet eller hører til en anden organisation).'
const LEADER_422 = 'En leder skal være medarbejder i den enhed, vedkommende leder.'

describe('[S156 RED] unit and leader are sent only when they changed (K6)', () => {
  it.each([
    ['the unit', { targetUnitId: DRIFT, unitChanged: true }, 'unit', 'unit'],
    ['the leader added', { designateUnitId: VEJL }, 'leaderAdd', 'leaderAdded'],
  ])('%s alone: one request', async (_label, patch, key, field) => {
    const result = await place(edit(patch))
    expect(server.keys()).toEqual([key])
    expect(answer(result).verdict).toBe('stored')
    expect(outcomes(result)).toEqual([[field, 'stored']])
  })

  it('the leader removed alone: one request', async () => {
    server.person('anna').leaderOf = [VEJL]
    const result = await place(edit({ removeLeaderUnitId: VEJL }))
    expect(server.keys()).toEqual(['leaderRemove'])
    expect(outcomes(result)).toEqual([['leaderRemoved', 'stored']])
  })

  it('a unit alone sends the version of the opening', async () => {
    await place(edit({ targetUnitId: DRIFT, unitChanged: true }))
    expect(server.writes().map((w) => w.ifMatch)).toEqual(['"5"'])
  })
})

describe('[S156 GUARD] a move does not also remove the leader', () => {
  // Mutation: send the DELETE when the unit changed too.
  it('unit changed and leader unticked: no DELETE', async () => {
    server.person('anna').leaderOf = [VEJL]
    await place(edit({ targetUnitId: DRIFT, unitChanged: true, removeLeaderUnitId: VEJL }))
    expect(server.of('leaderRemove')).toEqual([])
    expect(server.of('unit')).toHaveLength(1)
  })
})

describe('[S156 RED] what comes back from unit and leader (K6)', () => {
  it('name stored, unit refused: "partial", with the fixed sentence and not the server\'s', async () => {
    server.on('unit', { answer: { status: 422, body: { error: 'server text' } } })
    const result = await place(edit({ targetUnitId: DRIFT, unitChanged: true, designateUnitId: DRIFT }, { stamdata: { displayName: 'Anna B' } }))
    expect(server.keys()).toEqual(['user', 'unit'])
    expect(answer(result).verdict).toBe('partial')
    expect(outcomes(result)).toEqual([['displayName', 'stored'], ['unit', 'refused'], ['leaderAdded', 'notTried']])
    expect(answer(result).steps?.[1].reason).toBe(PLACEMENT_422)
  })

  it.each([
    [409, 'conflict'],
    [412, 'conflict'],
    [500, 'uncertain'],
  ])('unit answered %i: "%s"', async (status, verdict) => {
    server.on('unit', { answer: { status, body: { error: 'x' } } })
    const result = await place(edit({ targetUnitId: DRIFT, unitChanged: true }))
    expect(answer(result).verdict).toBe(verdict)
  })

  it('a transfer is stored and the leader refused: organisation and unit are stored', async () => {
    server.on('leaderAdd', { answer: { status: 422, body: { error: 'server text' } } })
    const result = await place(
      edit({ orgChanged: true, targetUnitId: INDKOEB, unitChanged: true, designateUnitId: INDKOEB }, { stamdata: { primaryOrgId: STY03 } }),
    )
    expect(outcomes(result)).toEqual([['organisation', 'stored'], ['unit', 'stored'], ['leaderAdded', 'refused']])
    expect(answer(result).verdict).toBe('partial')
    expect(answer(result).steps?.[2].reason).toBe(LEADER_422)
  })

  it('removing a leader who is gone (404) has its own sentence (15605)', async () => {
    const result = await place(edit({ removeLeaderUnitId: VEJL }))
    expect(outcomes(result)).toEqual([['leaderRemoved', 'refused']])
    expect(answer(result).steps?.[0].reason).toBe('Medarbejderen er ikke længere leder af enheden.')
  })
})

describe('[S156 RED] creation (K6, B-10, B-11)', () => {
  it('all three stored', async () => {
    const result = await place(create())
    expect(outcomes(result)).toEqual([['created', 'stored'], ['unit', 'stored'], ['leaderAdded', 'stored']])
    expect(answer(result).verdict).toBe('stored')
  })

  it.each([
    ['500', { answer: { status: 500, body: { error: 'x' } } }],
    ['no answer', { lose: true }],
  ])('"Opret" answered %s: uncertain whether the person was created', async (_label, rule) => {
    server.on('create', rule)
    const result = await place(create())
    expect(server.keys()).toEqual(['create'])
    expect(answer(result).verdict).toBe('uncertain')
    expect(outcomes(result)?.[0]).toEqual(['created', 'uncertain'])
  })

  it('"Opret" answered 409 stores nothing', async () => {
    server.on('create', { answer: { status: 409, body: { error: 'exists' } } })
    const result = await place(create())
    expect(answer(result).verdict).toBe('nothing')
    expect(outcomes(result)?.[0]).toEqual(['created', 'refused'])
  })

  it.each([
    [422, 'refused', 'partial', PLACEMENT_422],
    [409, 'refused', 'conflict', undefined],
    [412, 'refused', 'conflict', undefined],
    [500, 'uncertain', 'uncertain', undefined],
  ])('the unit answered %i: unit "%s", leader not tried', async (status, outcome, verdict, reason) => {
    server.on('unit', { answer: { status, body: { error: 'x' } } })
    const result = await place(create())
    expect(server.keys()).toEqual(['create', 'unit'])
    expect(outcomes(result)).toEqual([['created', 'stored'], ['unit', outcome], ['leaderAdded', 'notTried']])
    expect(answer(result).verdict).toBe(verdict)
    if (reason !== undefined) expect(answer(result).steps?.[1].reason).toBe(reason)
  })

  it.each([
    [422, 'refused', 'partial', LEADER_422],
    [409, 'refused', 'partial', 'Der findes allerede en aktiv enhed med dette navn.'],
    [500, 'uncertain', 'uncertain', undefined],
  ])('the leader answered %i: "%s"', async (status, outcome, verdict, reason) => {
    server.on('leaderAdd', { answer: { status, body: { error: 'server text' } } })
    const result = await place(create())
    expect(outcomes(result)).toEqual([['created', 'stored'], ['unit', 'stored'], ['leaderAdded', outcome]])
    expect(answer(result).verdict).toBe(verdict)
    if (reason !== undefined) expect(answer(result).steps?.[2].reason).toBe(reason)
  })
})
