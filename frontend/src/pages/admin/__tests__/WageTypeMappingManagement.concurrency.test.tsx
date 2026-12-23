// S152 ruling 101 — a change keeps the version it was opened on, and a write whose outcome is
// unknown (no answer, or a server fault) is never reported as refused.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { WageTypeMappingManagement } from '../WageTypeMappingManagement'
import { renderWithCalendar } from '../../../test/renderWithCalendar'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
vi.stubGlobal('localStorage', {
  getItem: () => 'test-token',
  setItem: () => {},
  removeItem: () => {},
})

const row = {
  timeType: 'NORMAL_WORK', wageType: 'SLS_0110', okVersion: 'OK24',
  agreementCode: 'AC', position: '', description: null as string | null, version: 4,
}
const colleagues = { ...row, wageType: 'SLS_0555', description: 'Rettet', version: 5 }

function answer(status: number, body: unknown) {
  return {
    ok: status < 300,
    status,
    headers: new Headers(),
    json: async () => body,
    text: async () => JSON.stringify(body),
  }
}

/** What the server holds now; every GET lists it. */
let stored: (typeof row)[]
let listFails: boolean
/** While set, a list read waits for it. */
let listHeld: Promise<void> | null
function serve(write: () => unknown) {
  mockFetch.mockImplementation(async (_url: string, init?: { method?: string }) => {
    if ((init?.method ?? 'GET') === 'GET') {
      await listHeld
      return listFails ? answer(503, { error: 'x' }) : answer(200, stored)
    }
    return write()
  })
}
/** No answer (status 0) or a server fault. */
const unknownAnswer = (status: number) => () => {
  if (status === 0) throw new TypeError('Failed to fetch')
  return answer(status, { error: 'boom' })
}
const conflict = () => answer(412, { expectedVersion: 4, actualVersion: 5 })

const calls = () => mockFetch.mock.calls.map(([url, init]) => ({
  url: String(url), method: String(init?.method ?? 'GET'),
  ifMatch: (init?.headers as Record<string, string> | undefined)?.['If-Match'],
  body: init?.body ? JSON.parse(String(init.body)) : undefined,
}))
const writes = () => calls().filter((c) => c.method !== 'GET')
const listReadAfterWrite = () => {
  const all = calls()
  return all.slice(all.findIndex((c) => c.method !== 'GET') + 1).some((c) => c.method === 'GET')
}

const field = (label: RegExp) => screen.getByLabelText(label) as HTMLInputElement
const type = (label: RegExp, value: string) => fireEvent.change(field(label), { target: { value } })
const click = async (name: string) => userEvent.setup().click(screen.getByRole('button', { name }))
const noClaimOfRefusal = () => {
  expect(document.body.textContent).not.toMatch(/ikke gemt|ikke oprettet|ikke slettet|afvist/)
  expect(document.body.textContent).not.toContain('{"')
}

async function renderPage() {
  renderWithCalendar('2025-06-16', <WageTypeMappingManagement />)
  await screen.findByText('SLS_0110')
}

async function editAndSave(wageType = 'SLS_0999') {
  await renderPage()
  await click('Rediger')
  type(/^Lønart for NORMAL_WORK/, wageType)
  await click('Gem')
}

beforeEach(() => {
  mockFetch.mockReset()
  stored = [row]
  listFails = false
  listHeld = null
})
afterEach(() => { vi.restoreAllMocks() })

describe('a change keeps the version it was opened on', () => {
  async function conflicted() {
    serve(conflict)
    stored = [row]
    await renderPage()
    await click('Rediger')
    type(/^Lønart for NORMAL_WORK/, 'SLS_0999')
    stored = [colleagues]
    await click('Gem')
    await screen.findByTestId('stale-conflict-banner')
  }

  it('pressed again before "Genindlæs" it still sends the opened version', async () => {
    await conflicted()
    await click('Gem')
    await waitFor(() => expect(writes()).toHaveLength(2))
    expect(writes().map((w) => w.ifMatch)).toEqual(['"4"', '"4"'])
  })

  it('after "Genindlæs" shows the stored code beside the typed one and sends nothing until chosen', async () => {
    await conflicted()
    await click('Genindlæs')
    await screen.findByText('Gemt nu: SLS_0555')
    expect(screen.getByText('Gemt nu: Rettet')).toBeInTheDocument()
    expect(field(/^Lønart for NORMAL_WORK/).value).toBe('SLS_0999')
    expect(screen.queryByRole('button', { name: 'Gem' })).toBeNull()
    fireEvent.keyDown(field(/^Lønart for NORMAL_WORK/), { key: 'Enter' })
    expect(writes()).toHaveLength(1)

    serve(() => answer(200, { ...row, wageType: 'SLS_0999', version: 6 }))
    await click('Gem mine i stedet')
    await waitFor(() => expect(writes()).toHaveLength(2))
    expect(writes()[1].ifMatch).toBe('"5"')
    expect(writes()[1].body.wageType).toBe('SLS_0999')
    await waitFor(() => expect(screen.queryByLabelText(/^Lønart for NORMAL_WORK/)).toBeNull())
  })

  it('"Behold det gemte" closes the edit without a write', async () => {
    await conflicted()
    await click('Genindlæs')
    await screen.findByText('Gemt nu: SLS_0555')
    await click('Behold det gemte')
    expect(screen.queryByLabelText(/^Lønart for NORMAL_WORK/)).toBeNull()
    expect(screen.getByText('SLS_0555')).toBeInTheDocument()
    expect(writes()).toHaveLength(1)
  })

  it('nothing is said about the opened row while the write is out', async () => {
    const other = { ...row, timeType: 'VACATION', wageType: 'SLS_0200' }
    stored = [row, other]
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    mockFetch.mockImplementation(async (_url: string, init?: { method?: string }) => {
      if ((init?.method ?? 'GET') === 'GET') return answer(200, stored)
      if (init?.method === 'PUT') return new Promise(() => {})
      return { ok: true, status: 204, headers: new Headers(), json: async () => null, text: async () => '' }
    })
    await renderPage()
    const rowButton = (code: string, name: string) =>
      within(screen.getByText(code).closest('tr') as HTMLElement).getByRole('button', { name })
    await userEvent.setup().click(rowButton('SLS_0110', 'Rediger'))
    await click('Gem')
    // Our change has landed and its answer not; another row's delete reads the list again.
    stored = [colleagues]
    await userEvent.setup().click(rowButton('SLS_0200', 'Slet'))
    await waitFor(() => expect(screen.queryByText('SLS_0200')).toBeNull())
    await screen.findByRole('table')
    expect(screen.queryByText(/Gemt nu/)).toBeNull()
  })

  it.each([
    ['"Genindlæs" after a conflict', conflict, true],
    ['a 404', () => answer(404, { error: 'Wage type mapping not found' }), false],
  ])('a row that is gone says so and keeps the typed code: %s', async (_name, write, reload) => {
    serve(write)
    await renderPage()
    await click('Rediger')
    type(/^Lønart for NORMAL_WORK/, 'SLS_0999')
    stored = []
    await click('Gem')
    if (reload) await click('Genindlæs')
    const notice = await screen.findByText(/findes ikke længere\. Du skrev lønart “SLS_0999”/)
    expect(notice.textContent).toContain('NORMAL_WORK (AC OK24)')
    await click('Luk')
    expect(screen.queryByText(/findes ikke længere/)).toBeNull()
  })

  it('delete sends the version of the row that was confirmed', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    stored = [row]
    serve(conflict)
    await renderPage()
    stored = [colleagues]
    await click('Slet')
    expect(writes()[0].ifMatch).toBe('"4"')
    await click('Genindlæs')
    await screen.findByText('SLS_0555')
    await click('Slet')
    expect(writes()[1].ifMatch).toBe('"5"')
    expect(window.confirm).toHaveBeenCalledTimes(2)
  })
})

describe.each([[0, 'Intet svar fra serveren'], [500, 'Serveren svarede med en fejl']])(
  'an unknown answer (status %i)', (status, lead) => {
    const sentence = (what: string) => `${lead} – det er uvist, om ${what}. Listen er hentet igen.`

    it('change: says it is unknown, reads the list again and keeps the typed code', async () => {
      serve(unknownAnswer(status))
      await editAndSave()
      await screen.findByText(sentence('ændringen blev gemt'), { exact: false })
      expect(listReadAfterWrite()).toBe(true)
      expect(field(/^Lønart for NORMAL_WORK/).value).toBe('SLS_0999')
      noClaimOfRefusal()
    })

    it('change that was stored: the stored code is shown beside the typed one', async () => {
      serve(() => { stored = [{ ...row, wageType: 'SLS_0999', version: 5 }]; return unknownAnswer(status)() })
      await editAndSave()
      await screen.findByText('Gemt nu: SLS_0999')
      expect(screen.queryByRole('button', { name: 'Gem' })).toBeNull()
    })

    it('delete: says it is unknown and reads the list again, also when the row is gone', async () => {
      vi.spyOn(window, 'confirm').mockReturnValue(true)
      serve(() => { stored = []; return unknownAnswer(status)() })
      await renderPage()
      await click('Slet')
      const notice = await screen.findByText(sentence('tilknytningen blev slettet'), { exact: false })
      expect(notice.textContent).toContain('NORMAL_WORK (AC OK24)')
      expect(listReadAfterWrite()).toBe(true)
      noClaimOfRefusal()
    })

    it('create: says it is unknown, reads the list again and keeps the typed text', async () => {
      serve(unknownAnswer(status))
      await renderPage()
      await click('Opret ny')
      type(/^Tidstype/, 'VACATION')
      type(/^Lønart/, 'SLS_1')
      type(/^OK Version/, 'OK24')
      type(/^Aftale/, 'AC')
      await click('Opret')
      await screen.findByText(sentence('tilknytningen blev oprettet'), { exact: false })
      expect(listReadAfterWrite()).toBe(true)
      expect(field(/^Lønart/).value).toBe('SLS_1')
      noClaimOfRefusal()
    })

    it('gap fill: says it is unknown, reads the list again and keeps the typed text', async () => {
      serve(unknownAnswer(status))
      await renderPage()
      await click('Udfyld manglende lønart')
      type(/^Tidstype/, 'PARENTAL_LEAVE')
      type(/^Lønart/, 'SLS_0200')
      type(/^OK Version/, 'OK24')
      type(/^Aftale/, 'AC')
      type(/^Første dag/, '2025-03-01')
      await click('Videre')
      await click('Bekræft og gem')
      await screen.findByText(sentence('udfyldningen blev gemt'), { exact: false })
      expect(listReadAfterWrite()).toBe(true)
      expect(field(/^Lønart/).value).toBe('SLS_0200')
      expect(screen.queryByRole('dialog')).toBeNull()
      noClaimOfRefusal()
    })

    it.each([['change'], ['create']])('%s: says the list is being read until it has been', async (kind) => {
      let release = () => {}
      serve(() => {
        listHeld = new Promise<void>((r) => { release = r })
        listFails = true
        return unknownAnswer(status)()
      })
      await renderPage()
      if (kind === 'change') {
        await click('Rediger')
        await click('Gem')
      } else {
        await click('Opret ny')
        type(/^Tidstype/, 'VACATION')
        type(/^OK Version/, 'OK24')
        type(/^Aftale/, 'AC')
        await click('Opret')
      }
      await screen.findByText(/Listen hentes igen\./)
      expect(document.body.textContent).not.toContain('Listen er hentet igen')
      release()
      await screen.findByText(/Listen kunne ikke hentes igen/)
      expect(document.body.textContent).not.toContain('Listen hentes igen.')
    })

    it('does not claim to have read a list it could not read', async () => {
      serve(() => { listFails = true; return unknownAnswer(status)() })
      await editAndSave()
      await screen.findByText(/Listen kunne ikke hentes igen/)
      expect(document.body.textContent).not.toContain('Listen er hentet igen')
      expect(within(screen.getByRole('table')).getByLabelText(/^Lønart for NORMAL_WORK/)).toBeInTheDocument()
    })
  })
