// The admin project page (S154 TASK-15407, REF part B "Page", contract K2). Expected texts and
// behaviour come from REF and K2, not from the page. The page is driven through a stubbed `fetch`, so
// the real api client and hooks run; only the toast and the login are mocked.
//
// Tags: [S154 RED] failed before the page task; [S154 GUARD] passed before it, and the comment above
// it names the mutation that turns it red.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { ProjectManagement } from '../ProjectManagement'

// The stylesheet's source, read as SkemaPage.cellClearAnnounced.test.tsx does.
type NodeFs = { readFileSync(path: string, encoding: 'utf8'): string }
type NodeUrl = { fileURLToPath(url: string): string }
const { readFileSync } = (await import(/* @vite-ignore */ 'node:fs' as string)) as unknown as NodeFs
const { fileURLToPath } = (await import(/* @vite-ignore */ 'node:url' as string)) as unknown as NodeUrl
const thisDir = fileURLToPath(import.meta.url).replace(/[^/\\]*$/, '')
const pageCss = readFileSync(thisDir + '../ProjectManagement.module.css', 'utf8')

const toastSpy = vi.fn()
vi.mock('../../../components/ui/Toast', () => ({
  useToast: () => ({ toast: toastSpy }),
}))

const auth = vi.hoisted(() => ({ orgId: 'STYX1' as string | null }))
vi.mock('../../../contexts/AuthContext', () => ({
  useAuth: () => ({ orgId: auth.orgId }),
}))

// jsdom lacks what Radix Select touches.
Element.prototype.hasPointerCapture = () => false
Element.prototype.setPointerCapture = () => {}
Element.prototype.releasePointerCapture = () => {}
Element.prototype.scrollIntoView = () => {}
vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} })

const mockStorage: Record<string, string> = { statstid_token: 'test-token' }
vi.stubGlobal('localStorage', {
  getItem: (k: string) => mockStorage[k] ?? null,
  setItem: (k: string, v: string) => { mockStorage[k] = v },
  removeItem: (k: string) => { delete mockStorage[k] },
})
Object.defineProperty(window, 'location', { value: { reload: vi.fn() }, writable: true })

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

// ── the server ───────────────────────────────────────────────────────────────

const org = (orgId: string, orgName: string, orgType: 'MAO' | 'ORGANISATION') => ({
  orgId, orgName, orgType,
  parentOrgId: orgType === 'MAO' ? null : 'MIN01',
  materializedPath: `/${orgId}/`, agreementCode: 'AC', okVersion: 'OK24',
})
const ministry = org('MIN01', 'Testministeriet', 'MAO')
const styx1 = org('STYX1', 'Styrelsen Et', 'ORGANISATION')
const styx2 = org('STYX2', 'Styrelsen To', 'ORGANISATION')
const LABEL1 = 'Styrelsen Et (STYX1)'
const LABEL2 = 'Styrelsen To (STYX2)'

const project = (projectId: string, projectCode: string, projectName: string) =>
  ({ projectId, projectCode, projectName, sortOrder: 0 })
const rows1 = [
  project('p-1', 'DRIFT-100', 'Drift og support'),
  project('p-2', 'PROJ-001', 'Systemudvikling'),
]
const rows2 = [project('p-9', 'ANDET-1', 'Andet arbejde')]

type Answer = { status: number; text: string } | 'offline' | 'pending'
const json = (body: unknown, status = 200): Answer => ({ status, text: JSON.stringify(body) })

interface Call { method: string; url: string; body: unknown }
let calls: Call[] = []

interface Server {
  orgs?: Answer
  list?: (orgId: string) => Answer
  write?: (method: string) => Answer
}

function serve(server: Server = {}) {
  const orgs = server.orgs ?? json([ministry, styx1, styx2])
  const list = server.list ?? ((id: string) => json(id === 'STYX2' ? rows2 : rows1))
  const write = server.write ?? ((method: string) =>
    method === 'DELETE' ? { status: 204, text: '' }
    : method === 'POST' ? json(project('p-new', 'NY-1', 'Nyt'), 201)
    : json({ projectId: 'p-1', updated: true }))
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    calls.push({ method, url, body: typeof init?.body === 'string' ? JSON.parse(init.body) : undefined })
    const answer = url === '/api/admin/organizations' ? orgs
      : method === 'GET' ? list(decodeURIComponent(url.split('/')[3]))
      : write(method)
    if (answer === 'pending') return new Promise(() => {})
    if (answer === 'offline') throw new TypeError('Failed to fetch')
    return {
      ok: answer.status >= 200 && answer.status < 300,
      status: answer.status,
      headers: new Headers(),
      json: async () => JSON.parse(answer.text),
      text: async () => answer.text,
    }
  })
}

beforeEach(() => {
  calls = []
  auth.orgId = 'STYX1'
  mockFetch.mockReset()
  toastSpy.mockReset()
})

// ── the page, as a user sees it ──────────────────────────────────────────────

type User = ReturnType<typeof userEvent.setup>
const PROMPT = 'Vælg en organisation for at se dens projekter.'
const NONE_YET = 'Ingen projekter oprettet endnu'
const FORBIDDEN = 'Du har ikke adgang til at ændre projekter i denne organisation.'
const FORBIDDEN_ANSWER = json({ error: 'Access denied', reason: 'Actor scope does not cover org' }, 403)

// The picker may be the shared Radix select or a native one; both are a combobox with options.
const picker = () => screen.findByRole('combobox')

async function optionLabels(user: User): Promise<string[]> {
  const box = await picker()
  await waitFor(() => expect(calls.some((c) => c.url === '/api/admin/organizations')).toBe(true))
  if (!(box instanceof HTMLSelectElement)) await user.click(box)
  const options = await screen.findAllByRole('option')
  const labels = options
    .filter((o) => !(o instanceof HTMLOptionElement && o.value === ''))
    .map((o) => o.textContent ?? '')
  if (!(box instanceof HTMLSelectElement)) await user.keyboard('{Escape}')
  return labels
}

async function choose(user: User, label: string) {
  const box = await picker()
  if (box instanceof HTMLSelectElement) {
    await user.selectOptions(box, await screen.findByRole('option', { name: label }))
  } else {
    await user.click(box)
    await user.click(await screen.findByRole('option', { name: label }))
  }
}

async function selected(): Promise<string> {
  const box = await picker()
  if (box instanceof HTMLSelectElement) return box.selectedOptions[0]?.textContent ?? ''
  return box.textContent ?? ''
}

const projectReads = () =>
  calls.filter((c) => c.method === 'GET' && c.url.startsWith('/api/projects/')).map((c) => c.url)
const writes = () => calls.filter((c) => c.method !== 'GET')

/** The first cell of every body row, in screen order. */
const codes = () =>
  Array.from(document.querySelectorAll('tbody tr td:first-child')).map((td) => td.textContent)

const rowOf = (name: string) => screen.getByText(name).closest('tr')!

const header = (name: string) => screen.getByRole('columnheader', { name: new RegExp(`^${name}`) })
async function clickHeader(user: User, name: string) {
  await user.click(within(header(name)).queryByRole('button') ?? header(name))
}

const searchBox = () =>
  screen.queryByRole('searchbox', { name: /søg/i }) ?? screen.getByRole('textbox', { name: /søg/i })

const input = (id: string) => document.getElementById(id) as HTMLInputElement

async function openPage(server: Server = {}) {
  serve(server)
  const user = userEvent.setup()
  const view = render(<ProjectManagement />)
  return { user, view }
}

async function openList(server: Server = {}) {
  const page = await openPage(server)
  await screen.findByText('Systemudvikling')
  return page
}

async function submitNew(user: User, code = 'NY-1', name = 'Nyt') {
  await user.click(screen.getByRole('button', { name: 'Tilføj projekt' }))
  await user.type(input('project-code'), code)
  await user.type(input('project-name'), name)
  await user.click(screen.getByRole('button', { name: 'Opret' }))
}

async function submitRename(user: User, name = 'Omdøbt') {
  await user.click(within(rowOf('Systemudvikling')).getByRole('button', { name: 'Rediger' }))
  await user.clear(input('project-name'))
  await user.type(input('project-name'), name)
  await user.click(screen.getByRole('button', { name: 'Gem ændringer' }))
}

async function confirmDeactivate(user: User) {
  await user.click(within(rowOf('Systemudvikling')).getByRole('button', { name: 'Deaktiver' }))
  await user.click(screen.getByRole('button', { name: 'Bekræft' }))
}

/** Raw JSON, "null", English and technical error text never reach the user. */
function expectNothingRaw() {
  // The button "Annuller" holds the letters "null"; everywhere else they are forbidden.
  const text = (document.body.textContent ?? '').split('Annuller').join('')
  for (const raw of ['{', '}', 'null', 'undefined', 'HTTP ', '<html', 'Access denied', 'Failed to fetch',
    'TypeError', 'SyntaxError', 'Error', 'Unauthorized', 'scope', 'Bad Gateway', 'Conflict']) {
    expect(text).not.toContain(raw)
  }
}

// ── the picker ───────────────────────────────────────────────────────────────

describe('ProjectManagement: choosing the organisation', () => {
  it('[S154 RED] offers the organisations as "Navn (ID)" and no ministry', async () => {
    auth.orgId = 'MIN01'
    const { user } = await openPage()
    expect(await optionLabels(user)).toEqual([LABEL1, LABEL2])
  })

  it('[S154 RED] a person on a ministry gets nothing preselected, the prompt, and no project read', async () => {
    auth.orgId = 'MIN01'
    const { user } = await openPage()
    expect((await screen.findAllByText(PROMPT)).length).toBeGreaterThan(0)
    const labels = await optionLabels(user)
    expect(labels).toContain(LABEL1) // control: the list did arrive
    expect(projectReads()).toEqual([])
    const add = screen.queryByRole('button', { name: /Tilf(ø|oe)j projekt/ })
    if (add) expect(add).toBeDisabled()
    expectNothingRaw()
  })

  it('[S154 RED] a person in STYX1 gets STYX1, named in the title', async () => {
    await openList()
    expect(await selected()).toContain(LABEL1)
    expect(screen.getByRole('heading', { name: /Styrelsen Et/ })).toBeDefined()
    expect(projectReads()).toEqual(['/api/projects/STYX1'])
    expect(screen.queryByText(PROMPT)).toBeNull()
  })

  it('[S154 RED] the only organisation is preselected when the person is elsewhere', async () => {
    auth.orgId = 'MIN01'
    await openPage({ orgs: json([ministry, styx2]) })
    await screen.findByText('Andet arbejde')
    expect(await selected()).toContain(LABEL2)
    expect(projectReads()).toEqual(['/api/projects/STYX2'])
  })

  it('[S154 RED] choosing STYX2 reads STYX2 and a new project is sent there, without sortOrder', async () => {
    const { user } = await openList()
    await choose(user, LABEL2)
    await screen.findByText('Andet arbejde')
    expect(screen.queryByText('Systemudvikling')).toBeNull()
    expect(screen.getByRole('heading', { name: /Styrelsen To/ })).toBeDefined()
    await submitNew(user)
    await waitFor(() => expect(writes()).toHaveLength(1))
    expect(writes()[0]).toEqual({
      method: 'POST', url: '/api/projects/STYX2',
      body: { projectCode: 'NY-1', projectName: 'Nyt' },
    })
  })

  it.each([['pending' as const], [json({ error: 'Access denied' }, 403)]])(
    "[S154 RED] the old organisation's rows are not shown under the new one (%#)",
    async (second) => {
      const { user } = await openList({ list: (id) => (id === 'STYX2' ? second : json(rows1)) })
      await choose(user, LABEL2)
      await waitFor(() => expect(projectReads()).toContain('/api/projects/STYX2'))
      await waitFor(() => expect(screen.queryByText('Systemudvikling')).toBeNull())
    },
  )

  it('[S154 RED] changing organisation closes an open create form', async () => {
    const { user } = await openList()
    await user.click(screen.getByRole('button', { name: 'Tilføj projekt' }))
    expect(screen.getByText('Nyt projekt')).toBeDefined() // control: it was open
    await choose(user, LABEL2)
    await screen.findByText('Andet arbejde')
    expect(screen.queryByText('Nyt projekt')).toBeNull()
  })

  it('[S154 RED] changing organisation closes an open edit form', async () => {
    const { user } = await openList()
    await user.click(within(rowOf('Systemudvikling')).getByRole('button', { name: 'Rediger' }))
    expect(screen.getByText('Rediger projekt')).toBeDefined()
    await choose(user, LABEL2)
    await screen.findByText('Andet arbejde')
    expect(screen.queryByText('Rediger projekt')).toBeNull()
  })
})

// ── the list ─────────────────────────────────────────────────────────────────

describe('ProjectManagement: the list', () => {
  it('[S154 RED] has code, name and actions, and no "Sortering"', async () => {
    const { user } = await openList()
    const names = screen.getAllByRole('columnheader')
      .map((th) => (th.textContent ?? '').replace(/[^A-Za-zÆØÅæøå ]/g, '').trim())
    expect(names).toEqual(['Projektkode', 'Projektnavn', 'Handlinger'])
    expect(screen.queryByText('Sortering')).toBeNull()
    // Not in the create form either.
    await user.click(screen.getByRole('button', { name: 'Tilføj projekt' }))
    expect(screen.queryByText('Sortering')).toBeNull()
    expect(screen.queryByRole('spinbutton')).toBeNull()
  })

  // Code order is character by character: capitals before small letters. `localeCompare` would give
  // a-1, B-1, Z-1.
  const mixed = json([project('1', 'a-1', 'Alfa'), project('2', 'Z-1', 'Beta'), project('3', 'B-1', 'Gamma')])

  it('[S154 RED] is in plain character order of the code and says so', async () => {
    await openPage({ list: () => mixed })
    await screen.findByText('Alfa')
    expect(codes()).toEqual(['B-1', 'Z-1', 'a-1'])
    expect(header('Projektkode')).toHaveAttribute('aria-sort', 'ascending')
  })

  it('[S154 RED] sorts both ways on each header and marks the sorted one with aria-sort', async () => {
    const { user } = await openPage({ list: () => mixed })
    await screen.findByText('Alfa')

    await clickHeader(user, 'Projektnavn')
    expect(codes()).toEqual(['a-1', 'Z-1', 'B-1']) // Alfa, Beta, Gamma
    expect(header('Projektnavn')).toHaveAttribute('aria-sort', 'ascending')
    expect(header('Projektkode').getAttribute('aria-sort') ?? 'none').toBe('none')

    await clickHeader(user, 'Projektnavn')
    expect(codes()).toEqual(['B-1', 'Z-1', 'a-1'])
    expect(header('Projektnavn')).toHaveAttribute('aria-sort', 'descending')

    await clickHeader(user, 'Projektkode')
    expect(header('Projektkode')).toHaveAttribute('aria-sort', 'ascending')
    expect(codes()).toEqual(['B-1', 'Z-1', 'a-1'])
    await clickHeader(user, 'Projektkode')
    expect(header('Projektkode')).toHaveAttribute('aria-sort', 'descending')
    expect(codes()).toEqual(['a-1', 'Z-1', 'B-1'])
  })

  it.each([['drift'], ['DRIFT-1'], ['support']])(
    '[S154 RED] searching "%s" matches code or name, and clearing brings all back',
    async (term) => {
      const { user } = await openList()
      await user.type(searchBox(), term)
      expect(codes()).toEqual(['DRIFT-100'])
      await user.clear(searchBox())
      expect(codes()).toEqual(['DRIFT-100', 'PROJ-001'])
    },
  )

  it('[S154 RED] a search without a hit does not say the organisation has no projects', async () => {
    const { user } = await openList()
    await user.type(searchBox(), 'findes-ikke')
    expect(screen.queryByText('Drift og support')).toBeNull()
    expect(screen.queryByText('Systemudvikling')).toBeNull()
    expect(screen.queryByText(NONE_YET)).toBeNull()
    expectNothingRaw()
  })

  // Mutation: render the empty row with another colSpan than the table's columns, or drop the text.
  it('[S154 RED] an organisation without projects says so across the three columns', async () => {
    await openPage({ list: () => json([]) })
    const cell = await screen.findByText(NONE_YET)
    expect(cell).toHaveAttribute('colspan', '3')
  })

  // Mutation: show the empty text while the read is unanswered, or show no loading indicator.
  it('[S154 GUARD] while the projects load it shows a loading indicator, not "no projects"', async () => {
    await openPage({ list: () => 'pending' })
    await waitFor(() => expect(projectReads()).toHaveLength(1))
    expect(screen.getByRole('status')).toBeDefined()
    expect(screen.queryByText(NONE_YET)).toBeNull()
  })

  const failures: [string, Answer][] = [
    ['403 with the English body', FORBIDDEN_ANSWER],
    ['502 with an HTML page', { status: 502, text: '<html><body>Bad Gateway</body></html>' }],
    ['500 with no body', { status: 500, text: '' }],
    ['200 that is not JSON', { status: 200, text: '<html>not json</html>' }],
    ['no connection', 'offline'],
  ]

  it.each(failures)('[S154 RED] a failed project read (%s): readable error and a retry', async (_n, failure) => {
    let broken = true
    const { user } = await openPage({ list: () => (broken ? failure : json(rows1)) })
    const retry = await screen.findByRole('button', { name: /prøv igen/i })
    expect(screen.getByRole('alert')).toBeDefined()
    expect(screen.queryByText(NONE_YET)).toBeNull()
    expectNothingRaw()
    broken = false
    await user.click(retry)
    await screen.findByText('Systemudvikling')
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it.each(failures)('[S154 RED] a failed organisation read (%s): readable error and a retry', async (_n, failure) => {
    serve({ orgs: failure })
    const user = userEvent.setup()
    render(<ProjectManagement />)
    const retry = await screen.findByRole('button', { name: /prøv igen/i })
    expect(screen.getByRole('alert')).toBeDefined()
    expectNothingRaw()
    serve() // the server answers again
    await user.click(retry)
    await waitFor(async () => expect(await optionLabels(user)).toContain(LABEL1))
  })
})

// ── writing ──────────────────────────────────────────────────────────────────

const writeActions: [string, (user: User) => Promise<void>][] = [
  ['create', (u) => submitNew(u)],
  ['rename', (u) => submitRename(u)],
  ['deactivate', (u) => confirmDeactivate(u)],
]

describe('ProjectManagement: writing', () => {
  // Mutation: send the create or rename to another URL, or add a member to a body.
  it('[S154 RED] rename sends only the name, deactivate sends no body', async () => {
    const { user } = await openList()
    await submitRename(user)
    await waitFor(() => expect(writes()).toHaveLength(1))
    expect(writes()[0]).toEqual({
      method: 'PUT', url: '/api/projects/STYX1/p-2', body: { projectName: 'Omdøbt' },
    })
    await waitFor(() => expect(screen.queryByText('Rediger projekt')).toBeNull())
    await confirmDeactivate(user)
    await waitFor(() => expect(writes()).toHaveLength(2))
    expect(writes()[1]).toEqual({ method: 'DELETE', url: '/api/projects/STYX1/p-2', body: undefined })
  })

  it('[S154 RED] deactivating says "Deaktiveret", never "Slettet"', async () => {
    const { user } = await openList()
    await confirmDeactivate(user)
    await waitFor(() => expect(toastSpy).toHaveBeenCalledTimes(1))
    expect(toastSpy.mock.calls[0][0].title).toBe('Deaktiveret')
    expect(JSON.stringify(toastSpy.mock.calls)).not.toContain('Slettet')
  })

  it('[S154 RED] a missing name is refused in Danish, with æ, ø and å, and nothing is sent', async () => {
    const { user } = await openList()
    await user.click(screen.getByRole('button', { name: 'Tilføj projekt' }))
    await user.type(input('project-code'), 'NY-1')
    await user.click(screen.getByRole('button', { name: 'Opret' }))
    expect(screen.getByText('Projektkode og projektnavn er påkrævet')).toBeDefined()
    expect(writes()).toEqual([])
  })

  it.each(writeActions)('[S154 RED] %s refused with 403 says so in Danish', async (_n, act) => {
    const { user } = await openList({ write: () => FORBIDDEN_ANSWER })
    await act(user)
    expect((await screen.findAllByText(FORBIDDEN)).length).toBeGreaterThan(0)
    expect(screen.getByText('Systemudvikling')).toBeDefined()
    expect(toastSpy.mock.calls.filter((c) => c[0].variant === 'success')).toEqual([])
    expectNothingRaw()
  })

  const refusals: [string, number, string, (user: User) => Promise<void>][] = [
    ['create on a ministry', 400, 'Et projekt kan kun oprettes på en organisation, ikke på et ministerium.',
      (u) => submitNew(u)],
    ['create with a used code', 409, 'Projektkoden er allerede brugt i organisationen, måske af et deaktiveret projekt.',
      (u) => submitNew(u)],
    ['rename with a refused name', 400, 'Projektnavnet må ikke være tomt.', (u) => submitRename(u)],
  ]

  it.each(refusals)('[S154 RED] %s: the server sentence is shown as it is (%i)', async (_n, status, sentence, act) => {
    const { user } = await openList({ write: () => json({ error: sentence }, status) })
    await act(user)
    expect((await screen.findAllByText(sentence)).length).toBeGreaterThan(0)
    expect(toastSpy.mock.calls.filter((c) => c[0].variant === 'success')).toEqual([])
    expectNothingRaw()
  })

  const unreadable: [string, Answer][] = [
    ['409 with an HTML page', { status: 409, text: '<html><body>Conflict</body></html>' }],
    ['409 without "error"', json({ title: 'Conflict' }, 409)],
    ['400 with error null', json({ error: null }, 400)],
    ['400 with the JSON text null', { status: 400, text: 'null' }],
    ['500 with no body', { status: 500, text: '' }],
    ['no connection', 'offline'],
  ]
  const cases = writeActions.flatMap(([name, act]) =>
    unreadable.map(([what, answer]) => [name, what, answer, act] as const))

  it.each(cases)('[S154 RED] %s answered by %s: a readable Danish error, nothing raw', async (_n, _w, answer, act) => {
    const { user } = await openList({ write: () => answer })
    await act(user)
    const alert = (await screen.findAllByRole('alert'))[0]
    expect(alert.textContent?.trim()).not.toBe('')
    expect(screen.getByText('Systemudvikling')).toBeDefined()
    expect(toastSpy.mock.calls.filter((c) => c[0].variant === 'success')).toEqual([])
    expectNothingRaw()
  })
})

// ── the edit form (the backend never stores the code on update) ──────────────

describe('ProjectManagement: the code is fixed once the project exists', () => {
  // Mutation: remove `disabled` from the code input in edit mode.
  it('[S154 GUARD] edit mode locks the code and leaves the name editable', async () => {
    const { user } = await openList()
    await user.click(within(rowOf('Systemudvikling')).getByRole('button', { name: 'Rediger' }))
    expect(input('project-code').value).toBe('PROJ-001')
    expect(input('project-code').disabled).toBe(true)
    expect(input('project-name').disabled).toBe(false)
  })

  it('[S154 RED] create mode keeps the code editable', async () => {
    const { user } = await openList()
    await user.click(screen.getByRole('button', { name: 'Tilføj projekt' }))
    expect(input('project-code').disabled).toBe(false)
  })
})

// ── switching organisation ───────────────────────────────────────────────────

describe('ProjectManagement: nothing from the old organisation follows to the new one', () => {
  // Red conditions: the message is still on the page after the switch.
  it.each(writeActions)('[S154 RED] a failed %s leaves no message after switching', async (_n, act) => {
    const { user } = await openList({ write: () => FORBIDDEN_ANSWER })
    await act(user)
    expect((await screen.findAllByText(FORBIDDEN)).length).toBeGreaterThan(0) // control
    await choose(user, LABEL2)
    await screen.findByText('Andet arbejde')
    expect(screen.queryByText(FORBIDDEN)).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  // Red conditions: STYX1's rows replace STYX2's when STYX1's read is answered last.
  it('[S154 RED] a slow read of the old organisation never fills the new one', async () => {
    serve()
    const answer = mockFetch.getMockImplementation()!
    let release = () => {}
    const released = new Promise<void>((resolve) => { release = resolve })
    let answered = false
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      const response = await answer(url, init)
      if (url === '/api/projects/STYX1') {
        await released
        answered = true
      }
      return response
    })
    const user = userEvent.setup()
    render(<ProjectManagement />)
    await waitFor(() => expect(projectReads()).toContain('/api/projects/STYX1'))
    await choose(user, LABEL2)
    await screen.findByText('Andet arbejde')
    release()
    await waitFor(() => expect(answered).toBe(true))
    await new Promise((resolve) => setTimeout(resolve, 0))
    expect(screen.getByText('Andet arbejde')).toBeDefined()
    expect(screen.queryByText('Systemudvikling')).toBeNull()
  })
})

// ── a write locks the page (Step 5a) ─────────────────────────────────────────

/** Holds the answer to every write until `release` is called; call after the page is open. */
function holdWrites() {
  const answer = mockFetch.getMockImplementation()!
  let release = () => {}
  const released = new Promise<void>((resolve) => { release = resolve })
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const response = await answer(url, init)
    if (init?.method && init.method !== 'GET') await released
    return response
  })
  return () => release()
}

const button = (name: string | RegExp) => screen.getByRole('button', { name })
const rowButtons = () => screen.getAllByRole('button', { name: /^(Rediger|Deaktiver)$/ })

describe('ProjectManagement: a write locks the page until it is answered', () => {
  // Red conditions: while the write is out, a control stays enabled or no "Gemmer…" is shown.
  it.each([['create', 'Oprettet'], ['rename', 'Gemt']] as const)(
    '[S154 RED] while a %s runs everything is locked; the answer unlocks and is reported', async (kind, title) => {
      const { user } = await openList()
      const release = holdWrites()
      await (kind === 'create' ? submitNew(user) : submitRename(user))
      const submit = button('Gemmer…')
      expect(submit).toBeDisabled()
      expect(submit).toHaveAttribute('aria-busy', 'true')
      expect(screen.getByRole('combobox')).toBeDisabled()
      expect(button('Annuller')).toBeDisabled()
      expect(button('Tilføj projekt')).toBeDisabled()
      for (const b of rowButtons()) expect(b).toBeDisabled()
      expect(input('project-name')).toHaveAttribute('readonly')
      release()
      await waitFor(() => expect(toastSpy).toHaveBeenCalledTimes(1))
      expect(toastSpy.mock.calls[0][0].title).toBe(title)
      expect(toastSpy.mock.calls[0][0].description).toContain('Styrelsen Et')
      expect(screen.getByRole('combobox')).toBeEnabled()
      expect(button('Tilføj projekt')).toBeEnabled()
    })

  it('[S154 RED] while a deactivation runs everything is locked; the answer names the organisation', async () => {
    const { user } = await openList()
    const release = holdWrites()
    await confirmDeactivate(user)
    const confirm = button('Gemmer…')
    expect(confirm).toBeDisabled()
    expect(confirm).toHaveAttribute('aria-busy', 'true')
    expect(screen.getByRole('combobox')).toBeDisabled()
    expect(button('Annuller')).toBeDisabled()
    expect(button('Tilføj projekt')).toBeDisabled()
    for (const b of rowButtons()) expect(b).toBeDisabled()
    release()
    await waitFor(() => expect(toastSpy).toHaveBeenCalledTimes(1))
    expect(toastSpy.mock.calls[0][0].description).toContain('Styrelsen Et')
    expect(screen.getByRole('combobox')).toBeEnabled()
  })

  it('[S154 RED] a slow write that fails says so in its own organisation', async () => {
    const { user } = await openList({ write: () => FORBIDDEN_ANSWER })
    const release = holdWrites()
    await submitNew(user)
    expect(screen.getByRole('combobox')).toBeDisabled()
    release()
    expect(await screen.findByText(FORBIDDEN)).toBeDefined()
    expect(screen.getByRole('heading', { name: /Styrelsen Et/ })).toBeDefined()
    expect(screen.getByRole('combobox')).toBeEnabled()
  })

  // Red conditions: the lock never ends, or the late answer closes or overwrites the newer form.
  it('[S154 RED] after 15 seconds without an answer the lock ends, the list is read again, and a late answer changes nothing', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    try {
      serve()
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
      render(<ProjectManagement />)
      await screen.findByText('Systemudvikling')
      const release = holdWrites()
      await submitNew(user)
      const reads = projectReads().length
      await act(() => vi.advanceTimersByTimeAsync(14_000))
      expect(screen.getByRole('combobox')).toBeDisabled() // control: still waiting
      await act(() => vi.advanceTimersByTimeAsync(1_500))
      expect(screen.getByText('Intet svar fra serveren – det er uvist, om projektet blev oprettet.')).toBeDefined()
      expect(screen.getByRole('combobox')).toBeEnabled()
      expect(projectReads().length).toBe(reads + 1)

      await user.click(within(rowOf('Drift og support')).getByRole('button', { name: 'Rediger' }))
      await act(async () => {
        release()
        await vi.advanceTimersByTimeAsync(100)
      })
      expect(screen.getByText('Rediger projekt')).toBeDefined()
      expect(input('project-name').value).toBe('Drift og support')
      expect(toastSpy).not.toHaveBeenCalled()
    } finally {
      vi.useRealTimers()
    }
  })
})

describe('ProjectManagement: focus, Enter and what is sent', () => {
  // Red conditions: the focus stays on the opener or falls to the page body.
  it('[S154 RED] opening a form focuses its first editable field; cancelling returns to the opener', async () => {
    const { user } = await openList()
    await user.click(button('Tilføj projekt'))
    expect(document.activeElement).toBe(input('project-code'))
    await user.click(button('Annuller'))
    expect(document.activeElement).toBe(button('Tilføj projekt'))
    const edit = within(rowOf('Systemudvikling')).getByRole('button', { name: 'Rediger' })
    await user.click(edit)
    expect(document.activeElement).toBe(input('project-name'))
    await user.click(button('Annuller'))
    expect(document.activeElement).toBe(edit)
  })

  it('[S154 RED] Enter saves, and the focus returns to the opener', async () => {
    const { user } = await openList()
    const edit = within(rowOf('Systemudvikling')).getByRole('button', { name: 'Rediger' })
    await user.click(edit)
    await user.type(input('project-name'), ' 2{Enter}')
    await waitFor(() => expect(writes()).toHaveLength(1))
    expect(writes()[0].body).toEqual({ projectName: 'Systemudvikling 2' })
    await waitFor(() => expect(screen.queryByText('Rediger projekt')).toBeNull())
    expect(document.activeElement).toBe(edit)
  })

  // Mutation: remove the useKeepFocus call. jsdom keeps the focus on a disabled button, so drop it by hand.
  it('[S154 RED] a failed save gives the focus back to the save button', async () => {
    const { user } = await openList({ write: () => FORBIDDEN_ANSWER })
    const release = holdWrites()
    await submitRename(user)
    input('project-name').focus() // jsdom will not blur a disabled button
    input('project-name').blur()
    expect(document.activeElement).toBe(document.body)
    release()
    await screen.findByText(FORBIDDEN)
    expect(document.activeElement).toBe(button('Gem ændringer'))
  })

  it('[S154 RED] cancelling a confirmation returns the focus to "Deaktiver"', async () => {
    const { user } = await openList()
    const row = rowOf('Systemudvikling')
    await user.click(within(row).getByRole('button', { name: 'Deaktiver' }))
    await user.click(button('Annuller'))
    expect(document.activeElement).toBe(within(row).getByRole('button', { name: 'Deaktiver' }))
  })

  it('[S154 RED] a failed deactivation returns the focus to "Deaktiver"', async () => {
    const { user } = await openList({ write: () => FORBIDDEN_ANSWER })
    await confirmDeactivate(user)
    await screen.findByText(FORBIDDEN)
    expect(document.activeElement).toBe(
      within(rowOf('Systemudvikling')).getByRole('button', { name: 'Deaktiver' }))
  })

  it('[S154 RED] after a deactivation the focus is on the heading', async () => {
    const { user } = await openList()
    await confirmDeactivate(user)
    await waitFor(() => expect(toastSpy).toHaveBeenCalled())
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: /Styrelsen Et/ }))
  })

  it('[S154 RED] a save whose opener is gone focuses the heading', async () => {
    let gone = false
    const { user } = await openList({ list: () => json(gone ? [rows1[0]] : rows1) })
    await submitRename(user)
    gone = false
    await waitFor(() => expect(screen.queryByText('Rediger projekt')).toBeNull())
    // The next read no longer has the project being renamed.
    await user.click(within(rowOf('Systemudvikling')).getByRole('button', { name: 'Rediger' }))
    gone = true
    await user.click(button('Gem ændringer'))
    await waitFor(() => expect(screen.queryByText('Rediger projekt')).toBeNull())
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: /Styrelsen Et/ }))
  })

  it('[S154 RED] deactivating the project being edited closes its form; another form stays', async () => {
    const { user } = await openList()
    await user.click(within(rowOf('Drift og support')).getByRole('button', { name: 'Rediger' }))
    await confirmDeactivate(user)
    await waitFor(() => expect(toastSpy).toHaveBeenCalledTimes(1))
    expect(screen.getByText('Rediger projekt')).toBeDefined() // control: another project's form
    await user.click(within(rowOf('Systemudvikling')).getByRole('button', { name: 'Rediger' }))
    await confirmDeactivate(user)
    await waitFor(() => expect(toastSpy).toHaveBeenCalledTimes(2))
    expect(screen.queryByText('Rediger projekt')).toBeNull()
  })

  it('[S154 RED] code and name are trimmed before they are sent', async () => {
    const { user } = await openList()
    await submitNew(user, '  NY-1 ', ' Nyt navn  ')
    await waitFor(() => expect(writes()).toHaveLength(1))
    expect(writes()[0].body).toEqual({ projectCode: 'NY-1', projectName: 'Nyt navn' })
    await waitFor(() => expect(screen.queryByText('Nyt projekt')).toBeNull())
    await submitRename(user, '  Omdøbt ')
    await waitFor(() => expect(writes()).toHaveLength(2))
    expect(writes()[1].body).toEqual({ projectName: 'Omdøbt' })
  })

  // Mutation: compare names with `<` as codes are (Aarhus would come first).
  it('[S154 GUARD] names sort in Danish order, "Aa" last', async () => {
    const list = json([project('1', 'D', 'Aarhus'), project('2', 'C', 'Ærø'),
      project('3', 'B', 'Zebra'), project('4', 'A', 'arkiv')])
    const { user } = await openPage({ list: () => list })
    await screen.findByText('Aarhus')
    await clickHeader(user, 'Projektnavn')
    const names = Array.from(document.querySelectorAll('tbody tr td:nth-child(2)')).map((td) => td.textContent)
    expect(names).toEqual(['arkiv', 'Zebra', 'Ærø', 'Aarhus'])
  })

  // Red conditions: the empty text is gray-400, which FRONTEND.md keeps for UI, not text.
  it('[S154 RED] the empty row uses the secondary text colour', () => {
    expect(pageCss.match(/\.emptyRow\s*\{[^}]*\}/)![0]).toContain('color: var(--color-text-secondary);')
  })
})

// ── the lock covers the write; the list is read on its own (Step 5a, cycle 2) ──

/** Holds the answer to every project read from now on until `release` is called. */
function holdReads() {
  const answer = mockFetch.getMockImplementation()!
  let release = () => {}
  const released = new Promise<void>((resolve) => { release = resolve })
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const response = await answer(url, init)
    if ((init?.method ?? 'GET') === 'GET' && url.startsWith('/api/projects/')) await released
    return response
  })
  return () => release()
}

const READ_FAILED = 'Projekterne kunne ikke hentes.'

/** The page on a clock the test moves; the list is what `rows` holds at each read. */
async function openOnClock(rows: () => unknown, write?: Server['write']) {
  serve({ list: () => json(rows()), write })
  const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
  render(<ProjectManagement />)
  await screen.findByText('Systemudvikling')
  return user
}

const pass = (ms: number) => act(async () => { await vi.advanceTimersByTimeAsync(ms) })

describe('ProjectManagement: after the write, the list is read on its own', () => {
  beforeEach(() => { vi.useFakeTimers({ shouldAdvanceTime: true }) })
  afterEach(() => { vi.useRealTimers() })

  // Red conditions: the lock waits for the read, or the read has no limit, or old rows can be edited.
  it('[S154 RED] answered at second 14 with a hanging read: unlocked at 14, the read error at 29', async () => {
    const user = await openOnClock(() => rows1)
    const releaseWrite = holdWrites()
    await submitNew(user)
    await pass(14_000)
    const releaseRead = holdReads()
    releaseWrite()
    await pass(100)
    expect(toastSpy).toHaveBeenCalledTimes(1)
    expect(screen.getByRole('combobox')).toBeEnabled()
    expect(button('Tilføj projekt')).toBeEnabled()
    for (const b of rowButtons()) expect(b).toBeDisabled()
    expect(screen.getByRole('status')).toBeDefined()

    await pass(13_900)
    expect(screen.queryByText(READ_FAILED)).toBeNull() // control: still waiting
    await pass(1_500)
    expect(screen.getByText(READ_FAILED)).toBeDefined()
    expect(button('Prøv igen')).toBeEnabled()
    for (const b of rowButtons()) expect(b).toBeEnabled()
    expect(screen.queryByRole('status')).toBeNull()

    releaseRead()
    await pass(100)
    expect(screen.getByText(READ_FAILED)).toBeDefined() // the late answer is dropped
  })

  // Red conditions: the late answer causes no read, so the list stays as it was.
  it('[S154 RED] a write answered after 15 seconds causes one silent read and nothing else', async () => {
    let rows = rows1
    const user = await openOnClock(() => rows)
    const release = holdWrites()
    await submitNew(user)
    await pass(15_500)
    const reads = projectReads().length
    rows = [...rows1, project('p-3', 'NY-1', 'Nyt fra serveren')]
    release()
    await pass(100)
    expect(projectReads().length).toBe(reads + 1)
    expect(screen.getByText('Nyt fra serveren')).toBeDefined()
    expect(screen.getByText('Nyt projekt')).toBeDefined() // the form stays
    expect(screen.queryByRole('status')).toBeNull()
    expect(toastSpy).not.toHaveBeenCalled()
  })

  it.each(['form', 'confirmation'] as const)(
    '[S154 RED] a read without the project closes its open %s and focuses the heading', async (what) => {
      let rows = rows1
      const user = await openOnClock(() => rows)
      const release = holdWrites()
      await submitNew(user)
      await pass(15_500)
      await user.click(button('Annuller'))
      const row = rowOf('Systemudvikling')
      await user.click(within(row).getByRole('button', { name: what === 'form' ? 'Rediger' : 'Deaktiver' }))
      rows = [rows1[0]]
      release()
      await pass(100)
      expect(screen.queryByText('Rediger projekt')).toBeNull()
      expect(screen.queryByRole('button', { name: 'Bekræft' })).toBeNull()
      expect(document.activeElement).toBe(screen.getByRole('heading', { name: /Styrelsen Et/ }))
    })

  it('[S154 RED] an unanswered deactivation whose re-read removes the row focuses the heading', async () => {
    let rows = rows1
    const user = await openOnClock(() => rows, () => 'offline')
    rows = [rows1[0]]
    const release = holdReads()
    await confirmDeactivate(user)
    await pass(100)
    release()
    await pass(100)
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: /Styrelsen Et/ }))
  })

  // Red conditions: search, a sort header or "Prøv igen" stays enabled while a write is out.
  it('[S154 RED] search and sorting are locked during a write', async () => {
    const user = await openOnClock(() => rows1)
    const release = holdWrites()
    await submitNew(user)
    expect(searchBox()).toBeDisabled()
    for (const name of ['Projektkode', 'Projektnavn']) expect(button(new RegExp(`^${name}`))).toBeDisabled()
    release()
    await pass(100)
    expect(searchBox()).toBeEnabled()
    expect(button(/^Projektnavn/)).toBeEnabled()
  })

  it('[S154 RED] "Prøv igen" is locked during a write', async () => {
    serve({ list: () => ({ status: 500, text: '' }) })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    render(<ProjectManagement />)
    await screen.findByText(READ_FAILED)
    const release = holdWrites()
    await submitNew(user)
    expect(button('Prøv igen')).toBeDisabled()
    release()
    await pass(100)
    expect(button('Prøv igen')).toBeEnabled()
  })
})

// ── a confirmed deactivation removes the row itself (Step 5a, cycle 3) ──

// S154 TASK-15415.
describe('ProjectManagement: a confirmed rename shows before the list is read', () => {
  // Red conditions: the old name stays in the row and fills the edit form, because the read that
  // would replace it never succeeds.
  it('[S154 RED] 200, then a failing read, and the row and the edit form have the new name', async () => {
    let broken = false
    const { user } = await openList({ list: () => (broken ? { status: 500, text: '' } : json(rows1)) })
    broken = true
    await submitRename(user)
    await screen.findByText('Projekterne kunne ikke hentes.')
    expect(screen.queryByText('Systemudvikling')).toBeNull()
    expect(screen.getByText('Drift og support')).toBeDefined() // control
    await user.click(within(rowOf('Omdøbt')).getByRole('button', { name: 'Rediger' }))
    expect(input('project-name').value).toBe('Omdøbt')
  })

  it('[S154 RED] a rename confirmed after 15 seconds shows although the read fails', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    try {
      let broken = false
      serve({ list: () => (broken ? { status: 500, text: '' } : json(rows1)) })
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
      render(<ProjectManagement />)
      await screen.findByText('Systemudvikling')
      const release = holdWrites()
      await submitRename(user)
      await pass(15_500)
      expect(screen.getByText('Systemudvikling')).toBeDefined() // control: not yet confirmed
      broken = true
      release()
      await pass(100)
      expect(screen.queryByText('Systemudvikling')).toBeNull()
      expect(screen.getByText('Omdøbt')).toBeDefined()
    } finally {
      vi.useRealTimers()
    }
  })
})

describe('ProjectManagement: a deactivated project is gone before the list is read', () => {
  // Red conditions: the row stays, editable, because the read that would remove it never succeeds.
  it('[S154 RED] 204, then a failing read, and the row is gone', async () => {
    let broken = false
    const { user } = await openList({ list: () => (broken ? { status: 500, text: '' } : json(rows1)) })
    broken = true
    await confirmDeactivate(user)
    await screen.findByText('Projekterne kunne ikke hentes.')
    expect(screen.queryByText('Systemudvikling')).toBeNull()
    expect(screen.getByText('Drift og support')).toBeDefined() // control
  })

  it('[S154 RED] a deactivation confirmed after 15 seconds removes the row although the read fails', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    try {
      let broken = false
      serve({ list: () => (broken ? { status: 500, text: '' } : json(rows1)) })
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
      render(<ProjectManagement />)
      await screen.findByText('Systemudvikling')
      const release = holdWrites()
      await confirmDeactivate(user)
      await pass(15_500)
      expect(screen.getByText('Systemudvikling')).toBeDefined() // control: not yet confirmed
      broken = true
      release()
      await pass(100)
      expect(screen.queryByText('Systemudvikling')).toBeNull()
    } finally {
      vi.useRealTimers()
    }
  })

  // jsdom lays nothing out, so the stylesheet is read. Red: the spinner takes room above the table.
  it('[S154 RED] the spinner of a re-read takes no room', () => {
    expect(pageCss.match(/\.reading\s*\{[^}]*\}/)?.[0]).toContain('height: 0;')
  })
})
