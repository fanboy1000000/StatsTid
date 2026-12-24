// S156 TASK-15607 (QUAL-324; REF B-14 to B-18, contract K7): the local agreement page opens on the
// agreement version in force and shows that row's central values. Expected texts and behaviour come
// from K7. The page is driven through a stubbed `fetch`, so the real api client and hooks run. The
// stub is a LOCAL administrator: the global list of agreement configurations answers 403.
//
// Tags: [S156 RED] fails before the page task; [S156 GUARD] passes before it, and the comment above it
// names the mutation that turns it red.
//
// Red conditions: before the change the page has two hand-written lists, opens on AC and OK24 whatever
// the constraints say, takes the central values from the global administrators' list, and reads the
// constraints only on the last tab. Each test's comment gives the failure text.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import { ConfigManagement } from '../ConfigManagement'

// jsdom lacks what Radix Select touches.
Element.prototype.hasPointerCapture = () => false
Element.prototype.setPointerCapture = () => {}
Element.prototype.releasePointerCapture = () => {}
Element.prototype.scrollIntoView = () => {}
vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} })

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const TODAY = '2026-06-15'
const ORG_LABEL = 'Styrelsen Et (STYX1)'
const orgs = [{
  orgId: 'STYX1', orgName: 'Styrelsen Et', orgType: 'ORGANISATION', parentOrgId: 'MIN01',
  materializedPath: '/MIN01/STYX1/', agreementCode: 'AC', okVersion: 'OK24',
}]

/** One row of the constraints read with K3's 23 members. */
function row(agreementCode: string, okVersion: string, inForceToday: boolean, over: Record<string, unknown> = {}) {
  return {
    agreementCode, okVersion, inForceToday,
    weeklyNormHours: 37, hasOvertime: false, hasMerarbejde: true,
    eveningSupplementEnabled: true, nightSupplementEnabled: true,
    weekendSupplementEnabled: true, holidaySupplementEnabled: true,
    onCallDutyEnabled: false, onCallDutyRate: 0,
    normModel: 'WEEKLY_HOURS', annualNormHours: 1924,
    eveningStart: 17, eveningEnd: 23, nightStart: 23, nightEnd: 6,
    eveningRate: 1.25, nightRate: 1.5, weekendSaturdayRate: 1.5, weekendSundayRate: 2, holidayRate: 2,
    ...over,
  }
}
const AC_ROWS = [row('AC', 'OK24', false), row('AC', 'OK26', true)]

/** A stored local profile as the server answers it. */
function storedProfile(over: Record<string, unknown> = {}) {
  return {
    profileId: '11111111-1111-1111-1111-111111111111', orgId: 'STYX1', agreementCode: 'AC',
    okVersion: 'OK26', effectiveFrom: '2026-05-01', effectiveTo: null, weeklyNormHours: null,
    maxOvertimeHoursPerPeriod: null, overtimeRequiresPreApproval: null, flexSettlementPeriod: null,
    flexCapTestPeriod: null, flexPlusCapHours: 10, flexMinusCapHours: null,
    flexDailyCreditCapHours: null, flexAboveCapAction: null, flexLeavingAction: null,
    officeHoursMonStart: null, officeHoursMonEnd: null, officeHoursTueStart: null,
    officeHoursTueEnd: null, officeHoursWedStart: null, officeHoursWedEnd: null,
    officeHoursThuStart: null, officeHoursThuEnd: null, officeHoursFriStart: null,
    officeHoursFriEnd: null, paidAbsenceCreditBasis: null, createdBy: 'admin@example.dk',
    createdAt: '2026-05-01T08:00:00Z', version: 1,
    ...over,
  }
}

const respond = (status: number, body: unknown, headers: Record<string, string> = {}) => ({
  ok: status < 400,
  status,
  headers: new Headers(headers),
  json: async () => body,
  text: async () => JSON.stringify(body),
})

const server = {
  rows: AC_ROWS as unknown[],
  constraintsFail: false,
  /** The stored profile per "agreement/version"; absent means 404, "central applies". */
  profiles: {} as Record<string, ReturnType<typeof storedProfile>>,
  putStatus: 200,
}
let calls: Array<{ method: string; path: string; body?: Record<string, unknown> }> = []

beforeEach(() => {
  server.rows = AC_ROWS
  server.constraintsFail = false
  server.profiles = {}
  server.putStatus = 200
  calls = []
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    const path = url.split('?')[0]
    calls.push({ method, path, body: init?.body ? JSON.parse(String(init.body)) : undefined })
    if (path === '/api/admin/organizations') return respond(200, orgs)
    if (path === '/api/config/constraints') {
      return server.constraintsFail ? respond(500, { error: 'boom' }) : respond(200, server.rows)
    }
    if (path === '/api/agreement-configs') return respond(403, { error: 'Forbidden' })
    const profile = /^\/api\/config\/STYX1\/profile\/([^/]+)\/([^/]+)(\/history)?$/.exec(path)
    if (profile) {
      if (profile[3]) return respond(200, [])
      if (method === 'PUT') return respond(server.putStatus, { error: 'Stale', expectedVersion: 1, actualVersion: 2 })
      const stored = server.profiles[`${profile[1]}/${profile[2]}`]
      return stored
        ? respond(200, stored, { ETag: `"${stored.version}"` })
        : respond(404, { error: 'none' })
    }
    throw new Error(`Unmocked fetch in ConfigManagement test: ${method} ${url}`)
  })
})

type User = ReturnType<typeof userEvent.setup>

async function choose(user: User, field: RegExp, option: string) {
  await user.click(screen.getByRole('combobox', { name: field }))
  await user.click(await screen.findByRole('option', { name: option }))
}

/** Renders the page, picks the organisation and waits for the editor of its profile. */
async function openPage(): Promise<User> {
  const user = userEvent.setup()
  renderWithCalendar(TODAY, <ConfigManagement />)
  await choose(user, /Organisation/, ORG_LABEL)
  await screen.findByRole('button', { name: /^(Gem (æ|ae)ndringer|Opret profil)$/ })
  return user
}

const combobox = (field: RegExp) => screen.getByRole('combobox', { name: field })
const profileReads = () =>
  calls.filter(c => c.method === 'GET' && /\/profile\/[^/]+\/[^/]+$/.test(c.path)).map(c => c.path)
const lastRead = () => profileReads().slice(-1)[0]
const dateInput = () => screen.getByLabelText(/G(æ|ae)lder fra/) as HTMLInputElement
const NOT_IN_FORCE = 'OK24 gælder ikke i dag. Ændringer virker kun for dage, hvor OK24 gjaldt.'
const pageText = () => document.body.textContent ?? ''

async function optionsOf(user: User, field: RegExp): Promise<string[]> {
  await user.click(combobox(field))
  const names = (await screen.findAllByRole('option')).map(o => o.textContent ?? '')
  await user.keyboard('{Escape}')
  return names
}

describe('the local agreement page opens on the version in force (B-14)', () => {
  // Fails: expected '/api/config/STYX1/profile/AC/OK24' to be '/api/config/STYX1/profile/AC/OK26'.
  it('[S156 RED] reads the profile of the row marked in force, and shows it chosen', async () => {
    await openPage()
    expect(lastRead()).toBe('/api/config/STYX1/profile/AC/OK26')
    expect(combobox(/OK-version/)).toHaveTextContent('OK26')
    expect(pageText()).not.toContain('gælder ikke i dag')
  })

  // The mark is the server's: the page does not work the version out itself.
  // GUARD (mutation: open on the last row, or on the version the browser's date resolves to).
  it('[S156 GUARD] follows the mark even when it is on the older version', async () => {
    server.rows = [row('AC', 'OK24', true), row('AC', 'OK26', false)]
    await openPage()
    expect(lastRead()).toBe('/api/config/STYX1/profile/AC/OK24')
  })

  // Fails: expected [ 'AC', 'AC_RESEARCH', …(3) ] to deeply equal [ 'HK' ].
  it('[S156 RED] offers the agreements and versions of the constraints read, not fixed lists', async () => {
    server.rows = [row('HK', 'OK26', true)]
    const user = await openPage()
    expect(await optionsOf(user, /Overenskomst/)).toEqual(['HK'])
    expect(await optionsOf(user, /OK-version/)).toEqual(['OK26'])
    expect(lastRead()).toBe('/api/config/STYX1/profile/HK/OK26')
  })

  // Fails: Unable to find an element with the text: OK24 gælder ikke i dag. …
  it('[S156 RED] a version not in force can be chosen and says it only reaches the days it applied', async () => {
    const user = await openPage()
    await choose(user, /OK-version/, 'OK24')
    expect(await screen.findByText(NOT_IN_FORCE)).toBeInTheDocument()
    await waitFor(() => expect(lastRead()).toBe('/api/config/STYX1/profile/AC/OK24'))
  })

  // Neither version holds a profile, so nothing but the choice changes under the editor.
  // Fails: expected '' to be '2026-06-15'.
  it('[S156 RED] "Gælder fra" starts as today, empty for a version not in force, and today again', async () => {
    const user = await openPage()
    expect(dateInput().value).toBe(TODAY)
    await choose(user, /OK-version/, 'OK24')
    await waitFor(() => expect(dateInput().value).toBe(''))
    await choose(user, /OK-version/, 'OK26')
    await waitFor(() => expect(dateInput().value).toBe(TODAY))
    expect(pageText()).not.toContain('gælder ikke i dag')
  })

  // Fails: expected '2026-05-01' to be '2026-06-15'.
  it('[S156 RED] a stored profile from 1 May starts with today, not with its own start', async () => {
    // Under both versions, so that the date and not the choice of version decides.
    server.profiles['AC/OK24'] = storedProfile({ okVersion: 'OK24' })
    server.profiles['AC/OK26'] = storedProfile()
    await openPage()
    expect(dateInput().value).toBe(TODAY)
  })
})

describe('the central values come from the constraints read (B-15)', () => {
  const OK26 = {
    normModel: 'ANNUAL_ACTIVITY', annualNormHours: 1673, eveningStart: 14, eveningEnd: 16,
    nightStart: 21, nightEnd: 5, eveningRate: 1.31, nightRate: 1.62, weekendSaturdayRate: 1.73,
    weekendSundayRate: 2.14, holidayRate: 2.71,
  }

  // Fails: Unable to find an element with the text: ANNUAL_ACTIVITY (the page shows "Ingen aktiv
  // central konfiguration fundet" because the global list answers 403).
  it('[S156 RED] a local administrator sees the eleven values of the row in force', async () => {
    server.rows = [row('AC', 'OK24', false, { annualNormHours: 1555 }), row('AC', 'OK26', true, OK26)]
    await openPage()
    expect(await screen.findByText('ANNUAL_ACTIVITY')).toBeInTheDocument()
    for (const value of [/^1673$/, /^14$/, /^16$/, /^21$/, /^5$/, /^1[.,]31$/, /^1[.,]62$/,
      /^1[.,]73$/, /^2[.,]14$/, /^2[.,]71$/]) {
      expect(screen.getByText(value)).toBeInTheDocument()
    }
    expect(screen.queryByText('1555')).toBeNull()
    expect(pageText()).not.toContain('Ingen aktiv central konfiguration')
  })

  // Fails: Unable to find an element with the text: Centrale overenskomster kunne ikke hentes.
  it('[S156 RED] a failed read says so, never that there is no central configuration, and reads again', async () => {
    server.constraintsFail = true
    const user = userEvent.setup()
    renderWithCalendar(TODAY, <ConfigManagement />)
    await choose(user, /Organisation/, ORG_LABEL)
    expect(await screen.findByText('Centrale overenskomster kunne ikke hentes.')).toBeInTheDocument()
    expect(pageText()).not.toContain('Ingen aktiv central konfiguration')

    server.constraintsFail = false
    const failed = screen.getByText('Centrale overenskomster kunne ikke hentes.')
    await user.click(within(failed.closest('[role="alert"]') as HTMLElement).getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(lastRead()).toBe('/api/config/STYX1/profile/AC/OK26'))
    expect(screen.queryByText('Centrale overenskomster kunne ikke hentes.')).toBeNull()
  })
})

describe('the conflict banner reads the profile again (B-18)', () => {
  // Fails: Unable to find an accessible element with the role "button" and name "Genindlæs".
  it('[S156 RED] "Genindlæs" fetches the stored profile and shows it', async () => {
    server.profiles['AC/OK24'] = storedProfile({ okVersion: 'OK24' })
    server.profiles['AC/OK26'] = storedProfile()
    server.putStatus = 412
    const user = await openPage()
    const cap = () => screen.getByLabelText('Loft for plussaldo på flex (timer)') as HTMLInputElement
    await user.clear(cap())
    await user.type(cap(), '12')
    await user.click(screen.getByRole('button', { name: /^Gem (æ|ae)ndringer$/ }))
    await screen.findByText(/for(æ|ae)ldet tilstand/)

    // Somebody else's save, which is what the conflict was about.
    for (const version of ['OK24', 'OK26']) {
      server.profiles[`AC/${version}`] = storedProfile({ okVersion: version, flexPlusCapHours: 20, version: 2 })
    }
    const readsBefore = profileReads().length
    await user.click(screen.getByRole('button', { name: 'Genindlæs' }))
    await waitFor(() => expect(profileReads().length).toBeGreaterThan(readsBefore))
    await waitFor(() => expect(cap().value).toBe('20'))
  })
})
