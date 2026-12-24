// S156 15608-T, contract K6 — what `saveEdit` sends, and what it answers (`verdict`, `steps`).
//
// Red conditions, on the code before 15608:
//  - "what is sent": the users PUT is always sent, with all of Navn, e-mail, organisation and
//    agreement, and the profile PUT with it. The `toEqual` on the list of writes fails first.
//  - "what comes back": the result has no `verdict` and no `steps`; the save goes on after a
//    refusal, so the list of writes is longer than expected.
//  - "unread": the birth date and the hire date are sent although they were never read.
//  - "409 on the child's sick day": a second GET reads the other person's version and adopts it.
// GUARD rows name their mutation.

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent, waitFor, cleanup } from '@testing-library/react'
import { useEditPerson, type EditSaveInput, type EditLiveState, type SaveEditResult } from '../useEditPerson'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import {
  anna,
  createPersonServer,
  INDKOEB,
  STY03,
  type PersonServer,
  type RequestKey,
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

function Harness({ input, live, onResult }: { input: EditSaveInput; live: EditLiveState; onResult: (r: SaveEditResult) => void }) {
  const { saveEdit } = useEditPerson()
  return <button onClick={async () => onResult(await saveEdit(input, live))}>save</button>
}

async function save(input: EditSaveInput, live: EditLiveState = liveFor(server)): Promise<SaveEditResult> {
  let captured: SaveEditResult | null = null
  renderWithCalendar(TODAY, <Harness input={input} live={live} onResult={(r) => (captured = r)} />)
  fireEvent.click(screen.getByText('save'))
  await waitFor(() => expect(captured).not.toBeNull())
  return captured as unknown as SaveEditResult
}

const bodies = () => server.writes().map((w) => [w.key, w.body])

describe('[S156 RED] saveEdit sends only what was changed (K6)', () => {
  it.each([
    ['the name', { stamdata: { displayName: 'Anna B' } }, ['user', { displayName: 'Anna B' }]],
    ['a cleared e-mail, as ""', { stamdata: { email: '' } }, ['user', { email: '' }]],
    ['the agreement, with the date', { stamdata: { agreementCode: 'HK' } }, ['user', { effectiveFrom: TODAY, agreementCode: 'HK' }]],
    ['the part-time, with both profile values', { profile: { partTimeFraction: '0.800' } }, ['profile', { effectiveFrom: TODAY, partTimeFraction: 0.8, position: 'Fuldmægtig' }]],
    ['the position, with both profile values', { profile: { position: 'Chef' } }, ['profile', { effectiveFrom: TODAY, partTimeFraction: 1, position: 'Chef' }]],
    ['the birth date', { entitlement: { birthDate: '1990-05-01' } }, ['birthDate', { birthDate: '1990-05-01' }]],
    ['the hire date', { entitlement: { employmentStartDate: '2021-03-01' } }, ['hireDate', { employmentStartDate: '2021-03-01' }]],
    ['the child\'s sick day', { entitlement: { childSickEligible: true } }, ['childSick', { eligible: true }]],
  ])('%s', async (_label, change, expected) => {
    const result = await save(inputFor(server, change))
    expect(bodies()).toEqual([expected])
    expect(answer(result).verdict).toBe('stored')
    expect(answer(result).steps?.every((s) => s.outcome === 'stored')).toBe(true)
  })

  it('a transfer carries the date, the organisation and the unit, and not the name', async () => {
    await save(inputFor(server, { stamdata: { primaryOrgId: STY03 }, rest: { unitId: INDKOEB } }))
    expect(bodies()).toEqual([['user', { effectiveFrom: TODAY, primaryOrgId: STY03, unitId: INDKOEB }]])
  })

  it.each([
    ['nothing changed', {}],
    ['spaces after the name and the position, and "1" for "1,000"', { stamdata: { displayName: 'Anna Andersen  ' }, profile: { partTimeFraction: '1', position: ' Fuldmægtig ' } }],
    ['only the date', { rest: { effectiveFrom: '2026-05-01' } }],
  ])('%s: nothing is sent', async (_label, change) => {
    const result = await save(inputFor(server, change))
    expect(server.writes()).toEqual([])
    expect(answer(result).verdict).toBe('nothing')
  })

  it('a part-time that is not a number is refused and nothing is sent, the changed name included', async () => {
    const result = await save(inputFor(server, { stamdata: { displayName: 'Anna B' }, profile: { partTimeFraction: 'abc' } }))
    expect(server.writes()).toEqual([])
    expect(JSON.stringify(result)).toContain('Deltid skal være et tal.')
    expect(answer(result).verdict).toBe('nothing')
  })

  it('with a planned change, the choice goes with the profile, and not with a name alone', async () => {
    server.person('anna').scheduledProfile = { effectiveFrom: '2026-12-01', effectiveTo: null, partTimeFraction: 0.6, position: 'Plan', employmentCategory: null }
    server.person('anna').scheduledAgreement = { effectiveFrom: '2026-12-01', effectiveTo: null, agreementCode: 'PROSA' }
    await save(
      inputFor(server, {
        stamdata: { displayName: 'Anna B' },
        profile: { partTimeFraction: '0.800' },
        rest: { stamdataCarryForward: true, profileCarryForward: false },
      }),
    )
    expect(bodies()).toEqual([
      ['user', { displayName: 'Anna B' }],
      ['profile', { effectiveFrom: TODAY, partTimeFraction: 0.8, position: 'Fuldmægtig', carryForwardToScheduledChange: false }],
    ])
  })

  it('the choice alone sends nothing', async () => {
    server.person('anna').scheduledProfile = { effectiveFrom: '2026-12-01', effectiveTo: null, partTimeFraction: 0.6, position: 'Plan', employmentCategory: null }
    await save(inputFor(server, { rest: { profileCarryForward: true, stamdataCarryForward: true } }))
    expect(server.writes()).toEqual([])
  })
})

describe('[S156 GUARD] every write sends the version the one before returned', () => {
  // Mutation: send the version of the opening with the second or a later write (the server answers 412).
  it('name, part-time, birth date and hire date in one save: If-Match 5, 6, 7, 8', async () => {
    await save(
      inputFor(server, {
        stamdata: { displayName: 'Anna B' },
        profile: { partTimeFraction: '0.800' },
        entitlement: { birthDate: '1990-05-01', employmentStartDate: '2021-03-01' },
      }),
    )
    expect(server.writes().map((w) => w.ifMatch)).toEqual(['"5"', '"6"', '"7"', '"8"'])
    expect(server.person('anna').version).toBe(9)
  })
})

describe('[S156 RED] an unread field is never sent (K6, ruling 26)', () => {
  // "Unread" as the drawer says it today: no version and an empty start value.

  it('the child\'s sick day that was not read is not sent, whatever its value says (ruling 68)', async () => {
    await save(
      inputFor(server, { stamdata: { displayName: 'Anna B' }, entitlement: { childSickEligible: true } }),
      { ...liveFor(server), childSickInitial: null },
    )
    expect(server.keys()).toEqual(['user'])
  })
  it.each([
    ['birth date', { birthDateVersion: null, birthDateInitial: '' }, { birthDate: '1990-05-01' }],
    ['hire date', { employmentStartVersion: null, employmentStartInitial: '' }, { employmentStartDate: '2021-03-01' }],
  ])('%s', async (_label, unread, typed) => {
    await save(
      inputFor(server, { stamdata: { displayName: 'Anna B' }, entitlement: typed }),
      { ...liveFor(server), ...unread },
    )
    expect(server.keys()).toEqual(['user'])
  })
})

/** Name, part-time, birth date, hire date and child's sick day, one request each. */
const fiveChanges = () =>
  inputFor(server, {
    stamdata: { displayName: 'Anna B' },
    profile: { partTimeFraction: '0.800' },
    entitlement: { birthDate: '1990-05-01', employmentStartDate: '2021-03-01', childSickEligible: true },
  })
const FIVE: [RequestKey, string][] = [
  ['user', 'displayName'],
  ['profile', 'partTime'],
  ['birthDate', 'birthDate'],
  ['hireDate', 'hireDate'],
  ['childSick', 'childSick'],
]
const expectedSteps = (failed: number, outcome: string) =>
  FIVE.map(([, field], i) => [field, i < failed ? 'stored' : i === failed ? outcome : 'notTried'])

describe('[S156 RED] no clear answer is "uncertain", and the save stops (K6, B-10)', () => {
  it.each(
    FIVE.flatMap(([key], i) => [
      [key, 'the server answers 500', i, { answer: { status: 500, body: { error: 'boom' } } }],
      [key, 'no answer comes', i, { lose: true }],
    ] as const),
  )('%s: %s', async (key, _label, index, rule) => {
    server.on(key, rule)
    const result = await save(fiveChanges())
    expect(server.keys()).toEqual(FIVE.slice(0, index + 1).map(([k]) => k))
    expect(answer(result).verdict).toBe('uncertain')
    expect(outcomes(result)).toEqual(expectedSteps(index, 'uncertain'))
  })
})

describe('[S156 RED] a refused old version is "conflict" (K6)', () => {
  it.each(FIVE.map(([key], i) => [key, i] as const))('412 on %s', async (key, index) => {
    server.on(key, { answer: { status: 412, body: { error: 'stale version', expectedVersion: 5, actualVersion: 9 } } })
    const result = await save(fiveChanges())
    expect(server.keys()).toEqual(FIVE.slice(0, index + 1).map(([k]) => k))
    expect(answer(result).verdict).toBe('conflict')
    expect(outcomes(result)).toEqual(expectedSteps(index, 'refused'))
    expect(answer(result).steps?.[index].reason).toBeUndefined()
  })

  it('somebody else made the child\'s-sick-day setting first: 409, their version is not adopted', async () => {
    const live = liveFor(server)
    server.person('anna').childSick = { eligible: true, version: 1 }
    const result = await save(inputFor(server, { entitlement: { childSickEligible: true } }), live)
    expect(server.requests.filter((r) => r.key === 'childSickGet')).toEqual([])
    expect(result.live.childSickVersion).toBeNull()
    expect(answer(result).verdict).toBe('conflict')
  })

  it.each(['user', 'profile', 'birthDate', 'hireDate'] as const)('409 on %s', async (key) => {
    server.on(key, { answer: { status: 409, body: { error: 'conflict' } } })
    const result = await save(fiveChanges())
    expect(answer(result).verdict).toBe('conflict')
  })

  it('409 on the hire date with a recorded end date is a refusal with the server\'s reason', async () => {
    server.on('hireDate', {
      answer: { status: 409, body: { error: 'rehire', message: 'En genansættelse er en ny periode.', recordedEmploymentEndDate: '2026-01-31' } },
    })
    const result = await save(inputFor(server, { entitlement: { employmentStartDate: '2026-02-01' } }))
    expect(answer(result).verdict).toBe('nothing')
    expect(answer(result).steps).toEqual([
      expect.objectContaining({ field: 'hireDate', outcome: 'refused', reason: 'En genansættelse er en ny periode.' }),
    ])
  })
})

describe('[S156 RED] a refusal stops the save and says what was stored (K6, B-9)', () => {
  it('only the part-time, refused: one request, "nothing"', async () => {
    server.on('profile', { answer: { status: 422, body: { error: 'Deltid er ikke tilladt' } } })
    const result = await save(inputFor(server, { profile: { partTimeFraction: '0.800' } }))
    expect(server.keys()).toEqual(['profile'])
    expect(answer(result).verdict).toBe('nothing')
  })

  it('name stored, part-time refused, birth date not tried: "partial", with the typed value and the reason', async () => {
    server.on('profile', { answer: { status: 422, body: { error: 'Deltid er ikke tilladt' } } })
    const result = await save(
      inputFor(server, {
        stamdata: { displayName: 'Anna B' },
        profile: { partTimeFraction: '0.800' },
        entitlement: { birthDate: '1990-05-01' },
      }),
    )
    expect(server.keys()).toEqual(['user', 'profile'])
    expect(answer(result).verdict).toBe('partial')
    expect(outcomes(result)).toEqual([['displayName', 'stored'], ['partTime', 'refused'], ['birthDate', 'notTried']])
    expect(answer(result).steps?.[1]).toMatchObject({ typed: expect.stringMatching(/0[.,]8/), reason: 'Deltid er ikke tilladt' })
  })

  it.each([
    [422, 'refused', 'nothing'],
    [500, 'uncertain', 'uncertain'],
  ])('name, e-mail and agreement in one request answered %i share one outcome', async (status, outcome, verdict) => {
    server.on('user', { answer: { status, body: { error: 'Nej' } } })
    const result = await save(
      inputFor(server, {
        stamdata: { displayName: 'Anna B', email: 'b@x.dk', agreementCode: 'HK' },
        entitlement: { birthDate: '1990-05-01' },
      }),
    )
    expect(server.keys()).toEqual(['user'])
    expect(outcomes(result)).toEqual([
      ['displayName', outcome], ['email', outcome], ['agreement', outcome], ['birthDate', 'notTried'],
    ])
    expect(answer(result).verdict).toBe(verdict)
  })

  it('a refused transfer does not name the name or the e-mail', async () => {
    server.on('user', { answer: { status: 422, body: { error: 'Nej' } } })
    const result = await save(inputFor(server, { stamdata: { primaryOrgId: STY03 }, rest: { unitId: INDKOEB } }))
    expect(outcomes(result)).toEqual([['organisation', 'refused'], ['unit', 'refused']])
  })

  it.each([
    [{ error: 'Teknisk tekst', message: 'Dansk besked.' }, 'Dansk besked.'],
    [{ error: 'Kun en fejltekst' }, 'Kun en fejltekst'],
  ])('the reason is the message, else the error, never the raw body (%o)', async (body, reason) => {
    server.on('birthDate', { answer: { status: 422, body } })
    const result = await save(inputFor(server, { entitlement: { birthDate: '1990-05-01' } }))
    expect(answer(result).steps?.[0].reason).toBe(reason)
  })

  it('a transfer\'s date refusal gives today\'s Danish sentence as the reason', async () => {
    server.on('user', {
      answer: { status: 400, body: { error: 'x', fields: [{ field: 'EffectiveFrom', code: 'EFFECTIVE_FROM_NOT_TODAY_OR_PAST', nearestValid: ['2026-07-16'] }] } },
    })
    const result = await save(inputFor(server, { stamdata: { primaryOrgId: STY03 }, rest: { unitId: null } }))
    expect(answer(result).steps?.[0].reason).toBe('En flytning til en anden organisation kan ikke dateres frem i tiden.')
  })
})
