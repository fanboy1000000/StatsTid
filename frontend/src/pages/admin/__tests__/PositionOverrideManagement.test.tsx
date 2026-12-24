import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, waitFor, fireEvent, within } from '@testing-library/react'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import { PositionOverrideManagement } from '../PositionOverrideManagement'
import type { PositionOverrideConfig } from '../../../hooks/usePositionOverrides'

// Mock fetch globally
const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

// S148 T23: the page reads the role (write buttons are for a GlobalAdmin) and the Copenhagen today.
vi.mock('../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: 'GlobalAdmin' }),
}))

// Mock localStorage
const mockStorage: Record<string, string> = {}
vi.stubGlobal('localStorage', {
  getItem: (key: string) => mockStorage[key] ?? null,
  setItem: (key: string, val: string) => { mockStorage[key] = val },
  removeItem: (key: string) => { delete mockStorage[key] },
})

// Prevent actual reload
const mockReload = vi.fn()
Object.defineProperty(window, 'location', {
  value: { reload: mockReload },
  writable: true,
})

const mockOverrides: PositionOverrideConfig[] = [
  {
    overrideId: '11111111-1111-1111-1111-111111111111',
    agreementCode: 'AC',
    okVersion: 'OK24',
    positionCode: 'DEPARTMENT_HEAD',
    status: 'ACTIVE',
    version: 1,
    weeklyNormHours: null,
    createdBy: 'SYSTEM_SEED',
    createdAt: '2026-03-08T00:00:00Z',
    updatedAt: '2026-03-08T00:00:00Z',
    appliesFrom: '0001-01-01',
    description: 'Department head override',
  },
  {
    overrideId: '22222222-2222-2222-2222-222222222222',
    agreementCode: 'AC',
    okVersion: 'OK24',
    positionCode: 'RESEARCHER',
    status: 'ACTIVE',
    version: 1,
    weeklyNormHours: null,
    createdBy: 'SYSTEM_SEED',
    createdAt: '2026-03-08T00:00:00Z',
    updatedAt: '2026-03-08T00:00:00Z',
    appliesFrom: '0001-01-01',
    description: null,
  },
]

beforeEach(() => {
  mockFetch.mockReset()
  mockReload.mockReset()
  Object.keys(mockStorage).forEach(k => delete mockStorage[k])
})

describe('PositionOverrideManagement', () => {
  it('renders the page title', () => {
    // Return a pending promise so loading stays true
    mockFetch.mockReturnValue(new Promise(() => {}))
    renderWithCalendar('2026-11-12', <PositionOverrideManagement />)
    expect(screen.getByText('Positionstilpasninger')).toBeDefined()
  })

  it('shows loading state initially', () => {
    mockFetch.mockReturnValue(new Promise(() => {}))
    renderWithCalendar('2026-11-12', <PositionOverrideManagement />)
    expect(screen.getByRole('status')).toBeDefined()
  })

  it('renders table with data after loading', async () => {
    mockFetch.mockResolvedValueOnce({
      ok: true,
      status: 200,
      json: async () => mockOverrides,
    })

    renderWithCalendar('2026-11-12', <PositionOverrideManagement />)

    await waitFor(() => {
      expect(screen.getByText('DEPARTMENT_HEAD')).toBeDefined()
    })

    expect(screen.getByText('RESEARCHER')).toBeDefined()
    expect(screen.getByText('Department head override')).toBeDefined()
  })

  // S150 TASK-15075 (F, 15075/L-2): the norm-period column is gone; the header cells and a row's cells still line up.
  it('lists no norm-period column, and every row has one cell per header', async () => {
    mockFetch.mockResolvedValueOnce({
      ok: true,
      status: 200,
      json: async () => mockOverrides,
    })

    renderWithCalendar('2026-11-12', <PositionOverrideManagement />)
    await waitFor(() => expect(screen.getByText('DEPARTMENT_HEAD')).toBeDefined())

    const headers = screen.getAllByRole('columnheader').map((h) => h.textContent)
    expect(headers).toContain('Ugentlig normtid')
    expect(headers.some((h) => /norm.?periode/i.test(h ?? ''))).toBe(false)
    const firstRow = screen.getByText('DEPARTMENT_HEAD').closest('tr') as HTMLElement
    expect(within(firstRow).getAllByRole('cell')).toHaveLength(headers.length)
  })
})

// S25 / TASK-2506 banner-with-retry test for PositionOverrideManagement.
//
// Mocks fetch to:
//   1. Return the loaded list on initial GET.
//   2. Return 412 with { expectedVersion, actualVersion } when the user clicks
//      "Deaktiver" (the deactivate POST goes through `apiFetchWithEtag`).
// Asserts the stale-state banner renders with the version pair and the
// "Genindlaes" button triggers a refetch + clears the banner.
describe('PositionOverrideManagement — 412 banner-with-retry', () => {
  beforeEach(() => {
    mockFetch.mockReset()
    mockReload.mockReset()
    Object.keys(mockStorage).forEach((k) => delete mockStorage[k])
  })

  it('shows the stale-conflict banner on 412 with expected/actual version pair', async () => {
    mockFetch.mockResolvedValueOnce({
      ok: true,
      status: 200,
      headers: new Headers(),
      json: async () => mockOverrides,
    })
    // Deactivate POST → 412 stale.
    mockFetch.mockResolvedValueOnce({
      ok: false,
      status: 412,
      headers: new Headers(),
      text: async () => JSON.stringify({
        error: 'Concurrency precondition failed',
        expectedVersion: 1,
        actualVersion: 4,
        currentState: { ...mockOverrides[0], version: 4 },
      }),
    })

    renderWithCalendar('2026-11-12', <PositionOverrideManagement />)

    await waitFor(() => {
      expect(screen.getByText('DEPARTMENT_HEAD')).toBeDefined()
    })

    // Find and click the "Deaktiver" button on the first row.
    const deactivateBtns = screen.getAllByText('Deaktiver')
    fireEvent.click(deactivateBtns[0])
    // S148 T23: the switch asks for its date first; the row's confirm button is the first "Deaktiver" now.
    fireEvent.click(screen.getAllByText('Deaktiver')[0])

    await waitFor(() => {
      const banner = screen.getByTestId('stale-conflict-banner')
      expect(banner).toBeDefined()
      expect(banner.textContent).toContain('Forventet version 1')
      expect(banner.textContent).toContain('aktuel version 4')
    })
  })

  it('Genindlaes button clears the banner and refetches', async () => {
    mockFetch.mockResolvedValueOnce({
      ok: true,
      status: 200,
      headers: new Headers(),
      json: async () => mockOverrides,
    })
    mockFetch.mockResolvedValueOnce({
      ok: false,
      status: 412,
      headers: new Headers(),
      text: async () => JSON.stringify({
        error: 'Concurrency precondition failed',
        expectedVersion: 1,
        actualVersion: 4,
      }),
    })
    // Refetch on Genindlaes.
    mockFetch.mockResolvedValueOnce({
      ok: true,
      status: 200,
      headers: new Headers(),
      json: async () => mockOverrides.map((o) => ({ ...o, version: 4 })),
    })

    renderWithCalendar('2026-11-12', <PositionOverrideManagement />)

    await waitFor(() => {
      expect(screen.getByText('DEPARTMENT_HEAD')).toBeDefined()
    })

    fireEvent.click(screen.getAllByText('Deaktiver')[0])
    // S148 T23: second click confirms the switch (the date step comes first).
    fireEvent.click(screen.getAllByText('Deaktiver')[0])

    await waitFor(() => {
      expect(screen.getByTestId('stale-conflict-banner')).toBeDefined()
    })

    fireEvent.click(screen.getByText(/Genindlæs/i))

    await waitFor(() => {
      expect(screen.queryByTestId('stale-conflict-banner')).toBeNull()
    })

    // Initial + deactivate + refetch.
    expect(mockFetch).toHaveBeenCalledTimes(3)
  })
})

// ── S156 TASK-15606 (QUAL-279; REF B-6 and B-7, contract K5) ──────────────────
// An edit or a switch keeps the row as it was when it was opened. The expected texts come from K5.
// The fake server below refuses a write whose If-Match is not the row's version, as the real one does.

const CHOOSE = 'Tilpasningen er ændret, siden du åbnede den. Vælg, hvad der skal gælde.'
const CLOSED = 'Tilpasningen er ændret imens. Prøv igen.'

interface Write { url: string; ifMatch: string | undefined; body: Record<string, unknown> }

function installOverrideServer(rows: PositionOverrideConfig[] = mockOverrides) {
  const server = { rows: rows.map((r) => ({ ...r })), writes: [] as Write[], reads: 0 }
  const respond = (status: number, body: unknown, etag?: string) => ({
    ok: status < 400,
    status,
    headers: new Headers(etag ? { ETag: etag } : {}),
    json: async () => body,
    text: async () => JSON.stringify(body),
  })
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    if (method === 'GET' && url === '/api/admin/position-overrides') {
      server.reads += 1
      return respond(200, server.rows)
    }
    const body = JSON.parse((init?.body as string) ?? '{}')
    if (method === 'POST' && url === '/api/admin/position-overrides') {
      const created = { ...mockOverrides[0], ...body, overrideId: '33333333-3333-3333-3333-333333333333', version: 1 }
      server.rows.push(created)
      return respond(201, created, '"1"')
    }
    const target = /^\/api\/admin\/position-overrides\/([^/]+)(\/(deactivate|activate))?$/.exec(url)
    const row = target ? server.rows.find((r) => r.overrideId === target[1]) : undefined
    if (!target || !row) throw new Error(`Unmocked fetch: ${method} ${url}`)
    const ifMatch = (init!.headers as Record<string, string>)['If-Match']
    server.writes.push({ url, ifMatch, body })
    if (ifMatch !== `"${row.version}"`) {
      return respond(412, { error: 'Concurrency precondition failed', expectedVersion: Number(ifMatch?.replace(/"/g, '')), actualVersion: row.version })
    }
    row.version += 1
    return respond(200, row, `"${row.version}"`)
  })
  return server
}

type Server = ReturnType<typeof installOverrideServer>

const rowOf = (positionCode: string) => screen.getByText(positionCode).closest('tr') as HTMLElement

async function openPage(rows?: PositionOverrideConfig[]) {
  const server = installOverrideServer(rows)
  renderWithCalendar('2026-11-12', <PositionOverrideManagement />)
  await screen.findByText('DEPARTMENT_HEAD')
  return server
}

/** Somebody else changes DEPARTMENT_HEAD on the server: hours 32, a new description, version 4. */
function changeElsewhere(server: Server) {
  Object.assign(server.rows[0], { weeklyNormHours: 32, description: 'Ændret af en anden', version: 4 })
}

/** Makes the page read the list again, by creating an override for another key. */
async function rereadByCreating(server: Server) {
  fireEvent.click(screen.getByRole('button', { name: 'Opret ny' }))
  fireEvent.change(screen.getByLabelText(/^Aftale/), { target: { value: 'AC' } })
  fireEvent.change(screen.getByLabelText(/^OK Version/), { target: { value: 'OK24' } })
  fireEvent.change(screen.getByLabelText(/^Stillingskode/), { target: { value: 'SPECIAL01' } })
  const before = server.reads
  fireEvent.click(screen.getByRole('button', { name: 'Opret' }))
  await screen.findByText('SPECIAL01')
  expect(server.reads).toBe(before + 1)
}

/** Opens the edit of DEPARTMENT_HEAD and types 34 hours and the description "Mit valg". */
function typeAnEdit() {
  const row = rowOf('DEPARTMENT_HEAD')
  fireEvent.click(within(row).getByRole('button', { name: 'Rediger' }))
  const hours = within(row).getByRole('spinbutton') as HTMLInputElement
  const description = within(row).getByRole('textbox') as HTMLInputElement
  fireEvent.change(hours, { target: { value: '34' } })
  fireEvent.change(description, { target: { value: 'Mit valg' } })
  return { row, hours, description }
}

function expectTheChoice(typed: ReturnType<typeof typeAnEdit>) {
  const { row, hours, description } = typed
  expect(hours.value).toBe('34')
  expect(description.value).toBe('Mit valg')
  expect(within(hours.closest('td') as HTMLElement).getByText(/Gemt nu: 32/)).toBeInTheDocument()
  expect(within(description.closest('td') as HTMLElement).getByText(/Gemt nu: Ændret af en anden/)).toBeInTheDocument()
  expect(screen.getByText(CHOOSE)).toBeInTheDocument()
  expect(within(row).getByRole('button', { name: 'Gem mine i stedet' })).toBeInTheDocument()
  expect(within(row).getByRole('button', { name: 'Behold det gemte' })).toBeInTheDocument()
  expect(within(row).queryByRole('button', { name: 'Gem' })).toBeNull()
}

describe('[S156] PositionOverrideManagement — the list is re-read under an open edit (B-6)', () => {
  // [S156 RED] Red conditions: the page takes the row from the new list, shows no "Gemt nu: 32" and
  // keeps "Gem", which would send version 4 and overwrite the other change.
  it('[S156 RED] shows what is stored beside what was typed, and sends nothing', async () => {
    const server = await openPage()
    const typed = typeAnEdit()
    changeElsewhere(server)
    await rereadByCreating(server)
    expectTheChoice(typed)
    expect(server.writes).toHaveLength(0)
  })

  // [S156 RED] Red conditions: there is no "Gem mine i stedet".
  it('[S156 RED] "Gem mine i stedet" sends the typed values with the stored version', async () => {
    const server = await openPage()
    typeAnEdit()
    changeElsewhere(server)
    await rereadByCreating(server)
    fireEvent.click(screen.getByRole('button', { name: 'Gem mine i stedet' }))
    await waitFor(() => expect(server.writes).toHaveLength(1))
    expect(server.writes[0].ifMatch).toBe('"4"')
    expect(server.writes[0].body).toMatchObject({ weeklyNormHours: 34, description: 'Mit valg' })
  })

  // [S156 RED] Red conditions: there is no "Behold det gemte".
  it('[S156 RED] "Behold det gemte" closes the edit and sends nothing', async () => {
    const server = await openPage()
    typeAnEdit()
    changeElsewhere(server)
    await rereadByCreating(server)
    fireEvent.click(screen.getByRole('button', { name: 'Behold det gemte' }))
    const row = rowOf('DEPARTMENT_HEAD')
    expect(within(row).queryByRole('spinbutton')).toBeNull()
    expect(within(row).getByText('32')).toBeInTheDocument()
    expect(within(row).getByText('Ændret af en anden')).toBeInTheDocument()
    expect(server.writes).toHaveLength(0)
  })

  // [S156 RED] The way a person meets it: 412, then "Genindlaes". Red conditions: after the re-read the
  // page shows "Gem" and no "Gemt nu: 32".
  it('[S156 RED] after a 412 and "Genindlaes" the typed values stand beside the stored ones', async () => {
    const server = await openPage()
    const typed = typeAnEdit()
    changeElsewhere(server)
    fireEvent.click(within(typed.row).getByRole('button', { name: 'Gem' }))
    await screen.findByTestId('stale-conflict-banner')
    const before = server.reads
    fireEvent.click(screen.getByRole('button', { name: /Genindlæs/ }))
    await waitFor(() => expect(server.reads).toBe(before + 1))
    await screen.findByText(CHOOSE)
    expectTheChoice(typed)
    expect(server.writes).toHaveLength(1)
  })

  // [S156 GUARD] The control. Mutation: offer the choice after every re-read.
  it('[S156 GUARD] a re-read that leaves the row as it was keeps "Gem"', async () => {
    const server = await openPage()
    const { row } = typeAnEdit()
    await rereadByCreating(server)
    expect(within(row).getByRole('button', { name: 'Gem' })).toBeInTheDocument()
    expect(screen.queryByText(CHOOSE)).toBeNull()
    expect(screen.queryByText(/Gemt nu:/)).toBeNull()
  })
})

const switches = [
  { kind: 'deactivate', button: 'Deaktiver', label: 'Deaktiveres fra', status: 'ACTIVE' as const },
  { kind: 'activate', button: 'Aktiver', label: 'Aktiveres fra', status: 'INACTIVE' as const },
]
const rowsWith = (status: 'ACTIVE' | 'INACTIVE') => [{ ...mockOverrides[0], status }, mockOverrides[1]]

describe('[S156] PositionOverrideManagement — the list is re-read under an open switch (B-6)', () => {
  // [S156 RED] Red conditions: the switch stays open and the sentence is not found.
  it.each(switches)('[S156 RED] an open $kind closes and says why', async ({ button, label, status }) => {
    const server = await openPage(rowsWith(status))
    fireEvent.click(within(rowOf('DEPARTMENT_HEAD')).getByRole('button', { name: button }))
    expect(screen.getByLabelText(label)).toBeInTheDocument()
    changeElsewhere(server)
    await rereadByCreating(server)
    expect(await screen.findByText(CLOSED)).toBeInTheDocument()
    expect(screen.queryByLabelText(label)).toBeNull()
    expect(server.writes).toHaveLength(0)
  })

  // [S156 GUARD] The control. Mutation: close the switch after every re-read.
  it.each(switches)('[S156 GUARD] an open $kind stays open when the row is unchanged', async ({ button, label, status }) => {
    const server = await openPage(rowsWith(status))
    fireEvent.click(within(rowOf('DEPARTMENT_HEAD')).getByRole('button', { name: button }))
    await rereadByCreating(server)
    expect(screen.getByLabelText(label)).toBeInTheDocument()
    expect(screen.queryByText(CLOSED)).toBeNull()
  })
})

describe('[S156] PositionOverrideManagement — changed by another, no re-read (B-7)', () => {
  // [S156 GUARD] Mutation: after a 412, take over the stored version (send again, or read again and
  // reset the fields).
  it('[S156 GUARD] the edit sends the version from the opening; 412 keeps the typed values', async () => {
    const server = await openPage()
    const { row, hours, description } = typeAnEdit()
    changeElsewhere(server)
    fireEvent.click(within(row).getByRole('button', { name: 'Gem' }))
    expect(await screen.findByTestId('stale-conflict-banner')).toBeInTheDocument()
    expect(server.writes).toHaveLength(1)
    expect(server.writes[0].ifMatch).toBe('"1"')
    expect(hours.value).toBe('34')
    expect(description.value).toBe('Mit valg')
  })

  // [S156 GUARD] The same for a switch.
  it.each(switches)('[S156 GUARD] a $kind sends the version from the opening and gets the banner', async ({ button, status }) => {
    const server = await openPage(rowsWith(status))
    fireEvent.click(within(rowOf('DEPARTMENT_HEAD')).getByRole('button', { name: button }))
    changeElsewhere(server)
    fireEvent.click(within(rowOf('DEPARTMENT_HEAD')).getByRole('button', { name: button }))
    expect(await screen.findByTestId('stale-conflict-banner')).toBeInTheDocument()
    expect(server.writes).toHaveLength(1)
    expect(server.writes[0].ifMatch).toBe('"1"')
  })
})

describe('[S156] PositionOverrideManagement — the person\'s own write is not another\'s change', () => {
  // [S156 GUARD] The date changes while the save is out, so the edit stays open. Mutation: keep the
  // row from the opening after a save that succeeded: the person's own write then reads as another's.
  it('[S156 GUARD] a save answered after the date was changed offers no choice, and "Gem" sends the new version', async () => {
    const server = await openPage()
    const { row } = typeAnEdit()
    fireEvent.click(within(row).getByRole('button', { name: 'Gem' }))
    fireEvent.change(within(row).getByLabelText('Ændringen gælder fra'), { target: { value: '2026-11-11' } })
    await waitFor(() => expect(within(row).getByRole('button', { name: 'Gem' })).toBeEnabled())
    expect(screen.queryByText(CHOOSE)).toBeNull()
    fireEvent.click(within(row).getByRole('button', { name: 'Gem' }))
    await waitFor(() => expect(server.writes).toHaveLength(2))
    expect(server.writes[1].ifMatch).toBe('"2"')
  })
})

// Ruling 71 (a): a switch that succeeded is done, whatever happened to its date meanwhile.
describe('[S156] PositionOverrideManagement — the date changes while a switch is out', () => {
  // [S156 RED] Red conditions: the step stays open, so its label is still found.
  it.each(switches)('[S156 RED] the $kind step closes when the write succeeded', async ({ button, label, status }) => {
    const server = await openPage(rowsWith(status))
    const answer = mockFetch.getMockImplementation()!
    let release = () => {}
    const gate = new Promise<void>((resolve) => { release = resolve })
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if (init?.method === 'POST') await gate
      return answer(url, init)
    })
    const row = rowOf('DEPARTMENT_HEAD')
    fireEvent.click(within(row).getByRole('button', { name: button }))
    fireEvent.click(within(row).getByRole('button', { name: button }))
    fireEvent.change(screen.getByLabelText(label), { target: { value: '2026-11-11' } })
    const before = server.reads
    release()
    await waitFor(() => expect(server.reads).toBe(before + 1))
    await waitFor(() => expect(screen.queryByLabelText(label)).toBeNull())
    expect(screen.queryByText(CLOSED)).toBeNull()
    expect(server.writes).toHaveLength(1)
  })
})

// Ruling 86 (a): nothing typed while a save is out can be thrown away, because nothing can be typed.
describe('[S156] PositionOverrideManagement — the fields are off while a save is out (ruling 86 a)', () => {
  /** Keeps every write unanswered; the returned function refuses it with a 500. */
  function holdWrites() {
    const answer = mockFetch.getMockImplementation()!
    let release = () => {}
    const gate = new Promise<void>((resolve) => { release = resolve })
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if (!init?.method || init.method === 'GET') return answer(url, init)
      await gate
      return {
        ok: false, status: 500, headers: new Headers(),
        json: async () => ({ error: 'boom' }), text: async () => '{"error":"boom"}',
      }
    })
    return () => release()
  }

  it('[S156 RED] the edit: hours, description and date are off, and on again with the text kept', async () => {
    await openPage()
    const { row, hours, description } = typeAnEdit()
    const date = within(row).getByLabelText('Ændringen gælder fra')
    const release = holdWrites()
    fireEvent.click(within(row).getByRole('button', { name: 'Gem' }))
    for (const field of [hours, description, date]) expect(field).toBeDisabled()
    release()
    await waitFor(() => expect(hours).toBeEnabled())
    for (const field of [description, date]) expect(field).toBeEnabled()
    expect(hours.value).toBe('34')
    expect(description.value).toBe('Mit valg')
  })

  // The date stays on: a date changed while the create is out is kept, so nothing can be thrown away.
  it('[S156 RED] the create form: what a success would empty is off, and on again with the text kept', async () => {
    await openPage()
    fireEvent.click(screen.getByRole('button', { name: 'Opret ny' }))
    const fields = [/^Aftale/, /^OK Version/, /^Stillingskode/, /^Ugentlig normtid$/, /^Beskrivelse$/, /^Gælder fra$/]
      .map((name) => screen.getByLabelText(name) as HTMLInputElement)
    ;['AC', 'OK24', 'SPECIAL01', '34', 'Mit valg', '2026-11-12']
      .forEach((value, i) => fireEvent.change(fields[i], { target: { value } }))
    const release = holdWrites()
    fireEvent.click(screen.getByRole('button', { name: 'Opret' }))
    const date = fields[5]
    for (const field of fields.slice(0, 5)) expect(field).toBeDisabled()
    expect(date).toBeEnabled()
    release()
    await waitFor(() => expect(fields[0]).toBeEnabled())
    for (const field of fields) expect(field).toBeEnabled()
    expect(fields[4].value).toBe('Mit valg')
  })

  it.each(switches)('[S156 RED] the $kind step: the date is off while the switch is out', async ({ button, label, status }) => {
    await openPage(rowsWith(status))
    const row = rowOf('DEPARTMENT_HEAD')
    fireEvent.click(within(row).getByRole('button', { name: button }))
    const date = screen.getByLabelText(label) as HTMLInputElement
    fireEvent.change(date, { target: { value: '2026-11-11' } })
    const release = holdWrites()
    fireEvent.click(within(row).getByRole('button', { name: button }))
    expect(date).toBeDisabled()
    release()
    await waitFor(() => expect(date).toBeEnabled())
    expect(date.value).toBe('2026-11-11')
  })
})
