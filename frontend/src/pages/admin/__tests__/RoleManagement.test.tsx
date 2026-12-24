// S156 TASK-15605 (QUAL-322, roles page; REF B-4 and B-5, contract K4). Expected texts and behaviour
// come from K4. The page is driven through a stubbed `fetch`, so the real api client and hooks run.
//
// Tags: [S156 RED] fails before the page task; [S156 GUARD] passes before it, and the comment above
// it names the mutation that turns it red.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { RoleManagement } from '../RoleManagement'

vi.mock('../../../components/ui/Toast', () => ({
  useToast: () => ({ toast: vi.fn() }),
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

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const ORG_LABEL = 'Styrelsen Et (STYX1)'
const orgs = [{
  orgId: 'STYX1', orgName: 'Styrelsen Et', orgType: 'ORGANISATION', parentOrgId: 'MIN01',
  materializedPath: '/MIN01/STYX1/', agreementCode: 'AC', okVersion: 'OK24',
}]
const users = [{
  userId: 'emp001', username: 'emp001', displayName: 'Anna And', email: null, primaryOrgId: 'STYX1',
  agreementCode: 'AC', employmentCategory: 'Standard', version: 1,
}]

const respond = (status: number, body: unknown) => ({
  ok: status < 400,
  status,
  headers: new Headers(),
  json: async () => body,
  text: async () => JSON.stringify(body),
})

const server = { orgsFail: false, usersFail: false, users: users as unknown[] }
beforeEach(() => {
  server.orgsFail = false
  server.usersFail = false
  server.users = users
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const path = url.split('?')[0]
    if (path === '/api/admin/organizations') {
      return server.orgsFail ? respond(500, { error: 'boom' }) : respond(200, orgs)
    }
    if (path === '/api/admin/organizations/STYX1/users') {
      return server.usersFail ? respond(500, { error: 'boom' }) : respond(200, server.users)
    }
    if (path === '/api/admin/users/emp001/roles') return respond(200, [])
    if (path === '/api/admin/roles/grant' && init?.method === 'POST') {
      return respond(201, {
        assignmentId: 'a1', roleId: 'LOCAL_HR', orgId: null, scopeType: 'GLOBAL', expiresAt: null,
        assignedAt: '2026-12-24T10:00:00Z', assignedBy: 'admin01',
      })
    }
    throw new Error(`Unmocked fetch in RoleManagement test: ${init?.method ?? 'GET'} ${url}`)
  })
})

type User = ReturnType<typeof userEvent.setup>

async function choose(user: User, root: HTMLElement, field: RegExp, option: string) {
  await user.click(within(root).getByRole('combobox', { name: field }))
  await user.click(await screen.findByRole('option', { name: option }))
}

/** Picks the organisation, waits for its people, picks Anna and opens "Tildel rolle". */
async function openGrantDialog(user: User) {
  const view = render(<RoleManagement />)
  await choose(user, view.container, /Organisation/, ORG_LABEL)
  await user.click(await screen.findByText('Anna And'))
  await user.click(screen.getByRole('button', { name: 'Tildel rolle' }))
  const dialog = await screen.findByRole('dialog')
  await choose(user, dialog, /Rolle/, 'Lokal HR')
  return dialog
}

async function grant(user: User, dialog: HTMLElement) {
  await user.click(within(dialog).getByRole('button', { name: 'Tildel' }))
  await waitFor(() => expect(mockFetch.mock.calls.some(([u]) => u === '/api/admin/roles/grant')).toBe(true))
  const call = mockFetch.mock.calls.find(([u]) => u === '/api/admin/roles/grant')!
  return JSON.parse((call[1] as RequestInit).body as string) as Record<string, unknown>
}

describe('[S156] RoleManagement — granting a role (B-4)', () => {
  // [S156 RED] Red conditions: the organisation field stays in the dialog (and the body carries
  // orgId "STYX1", the one the page had picked).
  it('[S156 RED] with scope "Global" the organisation is hidden and not sent', async () => {
    const user = userEvent.setup()
    const dialog = await openGrantDialog(user)
    await choose(user, dialog, /Scope-type/, 'Global')
    expect(within(dialog).queryByRole('combobox', { name: /Organisation/ })).toBeNull()
    const body = await grant(user, dialog)
    expect(body).toMatchObject({ userId: 'emp001', roleId: 'LOCAL_HR', scopeType: 'GLOBAL' })
    expect(body).not.toHaveProperty('orgId')
  })

  // [S156 GUARD] The control. Mutation: hide the field or drop orgId for every scope.
  it('[S156 GUARD] with "Kun organisation" the field is there and the organisation is sent', async () => {
    const user = userEvent.setup()
    const dialog = await openGrantDialog(user)
    await choose(user, dialog, /Scope-type/, 'Kun organisation')
    expect(within(dialog).getByRole('combobox', { name: /Organisation/ })).toBeInTheDocument()
    const body = await grant(user, dialog)
    expect(body).toMatchObject({ userId: 'emp001', roleId: 'LOCAL_HR', scopeType: 'ORG_ONLY', orgId: 'STYX1' })
  })
})

const failureAlert = (what: string) =>
  screen.findByText(`${what} kunne ikke hentes.`).then((text) => text.closest('[role="alert"]') as HTMLElement)

describe('[S156] RoleManagement — a read that failed (B-5)', () => {
  // [S156 RED] Red conditions: the page does not use the hook's error; "Organisationer kunne ikke
  // hentes." is not found.
  it('[S156 RED] organisations: it says so, and "Prøv igen" reads them', async () => {
    server.orgsFail = true
    const user = userEvent.setup()
    const view = render(<RoleManagement />)
    const alert = await failureAlert('Organisationer')
    expect(alert).not.toBeNull()
    server.orgsFail = false
    await user.click(within(alert).getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(screen.queryByText('Organisationer kunne ikke hentes.')).toBeNull())
    await choose(user, view.container, /Organisation/, ORG_LABEL)
    expect(await screen.findByText('Anna And')).toBeInTheDocument()
  })

  // [S156 RED] Red conditions: the empty list renders "Ingen brugere fundet i denne organisation."
  // and "Brugere kunne ikke hentes." is not found.
  it('[S156 RED] users: it says so, never "Ingen brugere fundet", and "Prøv igen" reads them', async () => {
    server.usersFail = true
    const user = userEvent.setup()
    const view = render(<RoleManagement />)
    await choose(user, view.container, /Organisation/, ORG_LABEL)
    const alert = await failureAlert('Brugere')
    expect(alert).not.toBeNull()
    expect(screen.queryByText(/Ingen brugere fundet/)).toBeNull()
    server.usersFail = false
    await user.click(within(alert).getByRole('button', { name: 'Prøv igen' }))
    expect(await screen.findByText('Anna And')).toBeInTheDocument()
    expect(screen.queryByText('Brugere kunne ikke hentes.')).toBeNull()
  })

  // [S156 GUARD] The control for the two above. Mutation: remove the empty sentence, or show the
  // failure for a list that was read and is empty.
  it('[S156 GUARD] a list that was read and is empty says "Ingen brugere fundet"', async () => {
    server.users = []
    const user = userEvent.setup()
    const view = render(<RoleManagement />)
    await choose(user, view.container, /Organisation/, ORG_LABEL)
    expect(await screen.findByText(/Ingen brugere fundet/)).toBeInTheDocument()
    expect(screen.queryByText(/kunne ikke hentes/)).toBeNull()
  })
})

// ── Ruling 66 (b): another organisation's people or another person's roles are never shown under
// the chosen one, and an empty list is claimed only after a read that succeeded.

/** Answers `path` with `answer`; every other request as before. */
function answerPath(path: string, answer: () => Promise<unknown>) {
  const base = mockFetch.getMockImplementation()!
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) =>
    url.split('?')[0] === path ? answer() : base(url, init))
}

const STYX2_LABEL = 'Styrelsen To (STYX2)'
const styx2 = { ...orgs[0], orgId: 'STYX2', orgName: 'Styrelsen To' }
const never = () => new Promise(() => {})

/** Shows STYX1's people, then picks STYX2, whose users are answered by `answer`. */
async function switchOrganisation(answer: () => Promise<unknown>) {
  answerPath('/api/admin/organizations', async () => respond(200, [...orgs, styx2]))
  answerPath('/api/admin/organizations/STYX2/users', answer)
  const user = userEvent.setup()
  const view = render(<RoleManagement />)
  await choose(user, view.container, /Organisation/, ORG_LABEL)
  await screen.findByText('Anna And')
  await choose(user, view.container, /Organisation/, STYX2_LABEL)
}

describe('[S156] RoleManagement — after switching organisation (ruling 66 b)', () => {
  // [S156 RED] Red conditions: the hook keeps STYX1's users when STYX2's read fails.
  it('[S156 RED] a failed read shows no people from the earlier organisation', async () => {
    await switchOrganisation(async () => respond(500, { error: 'boom' }))
    expect(await screen.findByText('Brugere kunne ikke hentes.')).toBeInTheDocument()
    expect(screen.queryByText('Anna And')).toBeNull()
    expect(screen.queryByText(/Ingen brugere fundet/)).toBeNull()
  })

  // [S156 RED] Red conditions: STYX1's users stay on screen while STYX2's read is out.
  it('[S156 RED] a read under way shows no people and claims no empty list', async () => {
    await switchOrganisation(never)
    expect(screen.queryByText('Anna And')).toBeNull()
    expect(screen.queryByText(/Ingen brugere fundet/)).toBeNull()
  })

  // [S156 RED] Red conditions: there is no "Prøv igen". It stays, off, while the read is out.
  it('[S156 RED] "Prøv igen" stays on screen, off, while the users are read again', async () => {
    server.usersFail = true
    const user = userEvent.setup()
    const view = render(<RoleManagement />)
    await choose(user, view.container, /Organisation/, ORG_LABEL)
    const alert = await failureAlert('Brugere')
    answerPath('/api/admin/organizations/STYX1/users', never)
    await user.click(within(alert).getByRole('button', { name: 'Prøv igen' }))
    expect(screen.getByText('Brugere kunne ikke hentes.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Prøv igen' })).toBeDisabled()
    expect(screen.queryByText(/Ingen brugere fundet/)).toBeNull()
  })
})

const ROLES_PATH = '/api/admin/users/emp001/roles'

async function chooseAnna() {
  const user = userEvent.setup()
  const view = render(<RoleManagement />)
  await choose(user, view.container, /Organisation/, ORG_LABEL)
  await user.click(await screen.findByText('Anna And'))
}

describe('[S156] RoleManagement — "Ingen roller tildelt" (ruling 66 b)', () => {
  // [S156 RED] Red conditions: a failed read leaves the list empty and the sentence is shown.
  it('[S156 RED] is not said after a failed read', async () => {
    answerPath(ROLES_PATH, async () => respond(500, { error: 'boom' }))
    await chooseAnna()
    await screen.findByRole('alert')
    expect(screen.queryByText(/Ingen roller tildelt/)).toBeNull()
  })

  // [S156 GUARD] Mutation: say the sentence while the read is out.
  it('[S156 GUARD] is not said while the read is out', async () => {
    answerPath(ROLES_PATH, never)
    await chooseAnna()
    expect(screen.queryByText(/Ingen roller tildelt/)).toBeNull()
  })

  // [S156 GUARD] The control. Mutation: remove the sentence.
  it('[S156 GUARD] is said after a read that answered with none', async () => {
    await chooseAnna()
    expect(await screen.findByText(/Ingen roller tildelt/)).toBeInTheDocument()
  })
})

describe('[S156] RoleManagement — the grant dialog while the grant is out (ruling 86 a)', () => {
  it('[S156 RED] its fields are off, and on again with the values kept after a refusal', async () => {
    const answer = mockFetch.getMockImplementation()!
    let release = () => {}
    const gate = new Promise<void>((resolve) => { release = resolve })
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if (init?.method !== 'POST') return answer(url, init)
      await gate
      return respond(500, { error: 'boom' })
    })
    const user = userEvent.setup()
    const dialog = await openGrantDialog(user)
    await choose(user, dialog, /Scope-type/, 'Kun organisation')
    const expires = within(dialog).getByLabelText('Udløber') as HTMLInputElement
    await user.type(expires, '2027-01-31')
    await user.click(within(dialog).getByRole('button', { name: 'Tildel' }))
    const fields = () => [...within(dialog).getAllByRole('combobox'), expires]
    for (const field of fields()) expect(field).toBeDisabled()
    release()
    await waitFor(() => expect(expires).toBeEnabled())
    for (const field of fields()) expect(field).toBeEnabled()
    expect(expires.value).toBe('2027-01-31')
  })
})

describe('[S156] RoleManagement — while the organisations are read (ruling 86 b)', () => {
  it('[S156 RED] the field says "Henter…", not "Vælg organisation"', async () => {
    mockFetch.mockImplementation(() => new Promise(() => {}))
    render(<RoleManagement />)
    const field = screen.getByRole('combobox', { name: /Organisation/ })
    expect(field).toHaveTextContent('Henter…')
    expect(document.body.textContent).not.toContain('Vælg organisation')
  })
})
