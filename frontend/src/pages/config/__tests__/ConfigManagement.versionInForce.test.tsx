// S156 TASK-15607 (QUAL-324; REF B-14 to B-18, contract K7): the local agreement page opens on the
// agreement version in force and shows that row's central values. Expected texts and behaviour come
// from K7 and ruling 74. The page is driven through a stubbed `fetch`, so the real api client and hooks run. The
// stub is a LOCAL administrator: the global list of agreement configurations answers 403.
//
// Tags: [S156 RED] fails before the page task; [S156 GUARD] passes before it, and the comment above it
// names the mutation that turns it red.
//
// Red conditions: before the change the page has two hand-written lists, opens on AC and OK24 whatever
// the constraints say, takes the central values from the global administrators' list, and reads the
// constraints only on the last tab. Each test's comment gives the failure text.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { act, screen, waitFor, within } from '@testing-library/react'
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
}, {
  orgId: 'STYX2', orgName: 'Styrelsen To', orgType: 'ORGANISATION', parentOrgId: 'MIN01',
  materializedPath: '/MIN01/STYX2/', agreementCode: 'AC', okVersion: 'OK24',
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
  orgsFail: false,
  profileFails: false,
  /** The stored profile per "agreement/version"; absent means 404, "central applies". */
  profiles: {} as Record<string, ReturnType<typeof storedProfile>>,
  putStatus: 200,
  /** The history rows per "agreement/version". */
  history: {} as Record<string, ReturnType<typeof storedProfile>[]>,
  /** Requests kept unanswered, by "METHOD path", until the test lets them go. */
  held: new Map<string, Promise<void>>(),
}
let calls: Array<{ method: string; path: string; body?: Record<string, unknown>; ifMatch: string | null }> = []

/** Keeps every "METHOD path" request unanswered; the returned function answers them. */
function hold(request: string): () => Promise<void> {
  let release = () => {}
  server.held.set(request, new Promise<void>(resolve => { release = resolve }))
  return () => act(async () => {
    server.held.delete(request)
    release()
    await new Promise(resolve => setTimeout(resolve, 0))
  })
}

beforeEach(() => {
  server.rows = AC_ROWS
  server.constraintsFail = false
  server.orgsFail = false
  server.profileFails = false
  server.profiles = {}
  server.putStatus = 200
  server.history = {}
  server.held = new Map()
  calls = []
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    const path = url.split('?')[0]
    calls.push({
      method, path,
      body: init?.body ? JSON.parse(String(init.body)) : undefined,
      ifMatch: new Headers(init?.headers).get('If-Match'),
    })
    await server.held.get(`${method} ${path}`)
    if (path === '/api/admin/organizations') {
      return server.orgsFail ? respond(500, { error: 'boom' }) : respond(200, orgs)
    }
    if (path === '/api/config/constraints') {
      return server.constraintsFail ? respond(500, { error: 'boom' }) : respond(200, server.rows)
    }
    if (path === '/api/agreement-configs') return respond(403, { error: 'Forbidden' })
    const profile = /^\/api\/config\/STYX[12]\/profile\/([^/]+)\/([^/]+)(\/history)?$/.exec(path)
    if (profile) {
      if (profile[3]) return respond(200, server.history[`${profile[1]}/${profile[2]}`] ?? [])
      if (method === 'PUT') {
        return server.putStatus === 200
          ? respond(200, storedProfile({ version: 2 }), { ETag: '"2"' })
          : respond(server.putStatus, { error: 'Stale', expectedVersion: 1, actualVersion: 2 })
      }
      if (server.profileFails) return respond(500, { error: 'boom' })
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

  // Fails without the constraints read: the page shows "Ingen aktiv central konfiguration fundet"
  // because the global list answers 403.
  it('[S156 RED] a local administrator sees the eleven values of the row in force', async () => {
    server.rows = [row('AC', 'OK24', false, { annualNormHours: 1555 }), row('AC', 'OK26', true, OK26)]
    await openPage()
    expect(await screen.findByText('Årlig aktivitet')).toBeInTheDocument()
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

// ── Ruling 74 (a): what is on the page belongs to the choice on the page. ──

const PROFILE = (version: string) => `/api/config/STYX1/profile/AC/${version}`
// OK24 is marked in force, so the page opens on it both before and after the change.
const OPENS_ON_OK24 = [row('AC', 'OK24', true), row('AC', 'OK26', false), row('HK', 'OK24', true)]
const plusCap = () => screen.getByLabelText('Loft for plussaldo på flex (timer)') as HTMLInputElement
const saveButton = () => screen.queryByRole('button', { name: /^(Gem (æ|ae)ndringer|Opret profil)$/ })
const answered = (version: string, cap: number, etag: number) =>
  storedProfile({ okVersion: version, flexPlusCapHours: cap, version: etag, createdBy: `${version}@example.dk` })

describe('an answer for an earlier choice changes nothing (ruling 74 a)', () => {
  beforeEach(() => {
    server.rows = OPENS_ON_OK24
    server.profiles['AC/OK24'] = answered('OK24', 24, 4)
    server.profiles['AC/OK26'] = answered('OK26', 26, 6)
  })

  // Fails: expected '26' to be '24' (the late OK26 answer replaces the OK24 profile).
  it('[S156 RED] a late profile answer is dropped: the new values show and its version is saved', async () => {
    const user = await openPage()
    const releaseOk26 = hold(`GET ${PROFILE('OK26')}`)
    await choose(user, /OK-version/, 'OK26')
    await choose(user, /OK-version/, 'OK24')
    await waitFor(() => expect(plusCap().value).toBe('24'))
    await releaseOk26()
    expect(plusCap().value).toBe('24')

    await user.clear(plusCap())
    await user.type(plusCap(), '30')
    await user.click(saveButton()!)
    await waitFor(() => expect(calls.some(c => c.method === 'PUT')).toBe(true))
    const put = calls.find(c => c.method === 'PUT')!
    expect(put.path).toBe(PROFILE('OK24'))
    expect(put.ifMatch).toBe('"4"')
  })

  // Fails: expected <button> to be null (the late answer ends the wait and shows OK26's profile).
  it('[S156 RED] a late answer does not end the wait for the choice now being read', async () => {
    const user = await openPage()
    const releaseOk26 = hold(`GET ${PROFILE('OK26')}`)
    await choose(user, /OK-version/, 'OK26')
    const releaseOk24 = hold(`GET ${PROFILE('OK24')}`)
    await choose(user, /OK-version/, 'OK24')
    await releaseOk26()
    expect(saveButton()).toBeNull()
    expect(screen.queryByDisplayValue('26')).toBeNull()
    await releaseOk24()
    await waitFor(() => expect(plusCap().value).toBe('24'))
  })

  // GUARD (mutation: the editor stays on screen while another choice is read, for example by
  // showing the wait only on the first read).
  it('[S156 GUARD] while the new choice is read, the old profile is not shown and cannot be saved', async () => {
    const user = await openPage()
    await user.clear(plusCap())
    await user.type(plusCap(), '30')
    hold(`GET ${PROFILE('OK26')}`)
    await choose(user, /OK-version/, 'OK26')
    expect(saveButton()).toBeNull()
    expect(screen.queryByDisplayValue('30')).toBeNull()
    expect(screen.queryByDisplayValue('24')).toBeNull()
  })

  // Fails: expected <page text> to contain 'OK24@example.dk' (the late OK26 rows replace them).
  it('[S156 RED] a late history answer is dropped', async () => {
    server.history['AC/OK24'] = [answered('OK24', 24, 3)]
    server.history['AC/OK26'] = [answered('OK26', 26, 5)]
    const user = await openPage()
    const releaseOk26 = hold(`GET ${PROFILE('OK26')}/history`)
    await choose(user, /OK-version/, 'OK26')
    await user.click(screen.getByRole('tab', { name: 'Historik' }))
    await choose(user, /OK-version/, 'OK24')
    await screen.findByText('OK24@example.dk')
    await releaseOk26()
    expect(pageText()).toContain('OK24@example.dk')
    expect(pageText()).not.toContain('OK26@example.dk')
  })
})

describe('nothing typed follows to another choice (ruling 74 a)', () => {
  // None of the choices holds a profile, so only the choice changes under the editor.
  // Fails, all three: expected '37' to be ''.
  it.each([
    ['organisation', /Organisation/, 'Styrelsen To (STYX2)', '/api/config/STYX2/profile/AC/OK24'],
    ['agreement', /Overenskomst/, 'HK', '/api/config/STYX1/profile/HK/OK24'],
    ['version', /OK-version/, 'OK26', '/api/config/STYX1/profile/AC/OK26'],
  ])('[S156 RED] a typed value is gone after a change of %s', async (_what, picker, option, path) => {
    server.rows = OPENS_ON_OK24
    const user = await openPage()
    await user.type(plusCap(), '37')
    await choose(user, picker, option)
    await waitFor(() => expect(profileReads()).toContain(path))
    await waitFor(() => expect(saveButton()).not.toBeNull())
    expect(plusCap().value).toBe('')
  })
})

describe('the pickers are off while a save is out (ruling 74 a)', () => {
  // Fails: the Organisation combobox is not disabled.
  it('[S156 RED] organisation, agreement and version are off until the save is answered', async () => {
    server.rows = OPENS_ON_OK24
    server.profiles['AC/OK24'] = answered('OK24', 24, 4)
    server.putStatus = 412
    const user = await openPage()
    const releasePut = hold(`PUT ${PROFILE('OK24')}`)
    await user.clear(plusCap())
    await user.type(plusCap(), '30')
    await user.click(saveButton()!)
    for (const picker of [/Organisation/, /Overenskomst/, /OK-version/]) {
      expect(combobox(picker)).toBeDisabled()
    }
    await releasePut()
    for (const picker of [/Organisation/, /Overenskomst/, /OK-version/]) {
      await waitFor(() => expect(combobox(picker)).toBeEnabled())
    }
  })
})

describe('several rows in force (ruling 74 c)', () => {
  // HK stands before AC in the server's answer, so neither the alphabet nor a fixed list gives it.
  // Fails: expected '/api/config/STYX1/profile/AC/OK24' to be '/api/config/STYX1/profile/HK/OK26'.
  it("[S156 RED] the page opens on the first of them in the server's order", async () => {
    server.rows = [row('AC', 'OK24', false), row('HK', 'OK26', true), row('AC', 'OK26', true)]
    await openPage()
    expect(lastRead()).toBe('/api/config/STYX1/profile/HK/OK26')
    expect(combobox(/Overenskomst/)).toHaveTextContent('HK')
    expect(combobox(/OK-version/)).toHaveTextContent('OK26')
  })
})

describe('the tabs are off while a save is out (ruling 83 b)', () => {
  it('[S156 RED] no tab can be opened until the save is answered', async () => {
    server.profiles['AC/OK26'] = storedProfile()
    server.putStatus = 412
    const user = await openPage()
    const releasePut = hold(`PUT ${PROFILE('OK26')}`)
    await user.clear(plusCap())
    await user.type(plusCap(), '30')
    await user.click(saveButton()!)
    for (const tab of screen.getAllByRole('tab')) expect(tab).toBeDisabled()
    await releasePut()
    for (const tab of screen.getAllByRole('tab')) await waitFor(() => expect(tab).toBeEnabled())
  })
})

describe('the focus after the profile is read again (ruling 83 f)', () => {
  const heading = () => screen.getByRole('heading', { level: 2, name: 'Styrelsen Et' })

  it.each([
    ['a save', 200],
    ['"Genindlæs"', 412],
  ])('[S156 RED] goes to the editor\'s heading after %s', async (_what, status) => {
    server.profiles['AC/OK26'] = storedProfile()
    server.putStatus = status
    const user = await openPage()
    expect(document.activeElement).not.toBe(heading())
    await user.clear(plusCap())
    await user.type(plusCap(), '30')
    // Held, so that the read is out long enough to be drawn, as over a network.
    let releaseRead = () => Promise.resolve()
    if (status === 200) releaseRead = hold(`GET ${PROFILE('OK26')}`)
    await user.click(saveButton()!)
    if (status === 412) {
      const reread = await screen.findByRole('button', { name: 'Genindlæs' })
      releaseRead = hold(`GET ${PROFILE('OK26')}`)
      await user.click(reread)
    }
    await screen.findByText('Indlæser profil...')
    await releaseRead()
    await waitFor(() => expect(document.activeElement).toBe(heading()))
  })
})

describe('a failed read of the profile (ruling 83 g)', () => {
  it('[S156 RED] says so, offers "Prøv igen" and then shows the profile', async () => {
    server.profiles['AC/OK26'] = storedProfile()
    server.profileFails = true
    const user = userEvent.setup()
    renderWithCalendar(TODAY, <ConfigManagement />)
    await choose(user, /Organisation/, ORG_LABEL)
    const failed = await screen.findByText('Den lokale profil kunne ikke hentes.')
    expect(saveButton()).toBeNull()

    server.profileFails = false
    await user.click(within(failed.closest('[role="alert"]') as HTMLElement).getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(plusCap().value).toBe('10'))
    expect(screen.queryByText('Den lokale profil kunne ikke hentes.')).toBeNull()
    expect(document.activeElement).toBe(screen.getByRole('heading', { level: 2, name: 'Styrelsen Et' }))
  })
})

describe('the organisations (ruling 86 b)', () => {
  it('[S156 RED] while they are read the page says "Henter…", not "Vælg organisation"', async () => {
    const release = hold('GET /api/admin/organizations')
    renderWithCalendar(TODAY, <ConfigManagement />)
    expect(combobox(/Organisation/)).toHaveTextContent('Henter…')
    expect(pageText()).not.toContain('Vælg organisation')
    expect(pageText()).not.toContain('Vælg en organisation')
    await release()
    await waitFor(() => expect(combobox(/Organisation/)).toHaveTextContent('Vælg organisation...'))
    expect(pageText()).not.toContain('Henter…')
  })

  it('[S156 RED] a failed read says so, offers "Prøv igen" and then lists them', async () => {
    server.orgsFail = true
    const user = userEvent.setup()
    renderWithCalendar(TODAY, <ConfigManagement />)
    const failed = await screen.findByText('Organisationer kunne ikke hentes.')
    expect(pageText()).not.toContain('Vælg organisation, overenskomst')

    server.orgsFail = false
    await user.click(within(failed.closest('[role="alert"]') as HTMLElement).getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(screen.queryByText('Organisationer kunne ikke hentes.')).toBeNull())
    await choose(user, /Organisation/, ORG_LABEL)
    expect(await screen.findByRole('button', { name: 'Opret profil' })).toBeInTheDocument()
  })
})
