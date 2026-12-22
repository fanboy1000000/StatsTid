// The agreement editor never loses or publishes something else than the screen shows
// (QUAL-311; AC-10, AC-11, AC-12).
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, waitFor, fireEvent, within } from '@testing-library/react'
import { MemoryRouter, Routes, Route, Link } from 'react-router'
import { AgreementConfigEditor } from '../AgreementConfigEditor'
import { flushAndLock } from '../../../lib/pageSaves'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import { CONFIG_ID, draftConfig } from './agreementConfigFixture'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const quota = {
  configId: 'e-1',
  entitlementType: 'CARE_DAY',
  agreementCode: 'AC',
  okVersion: 'OK24',
  annualQuota: 2,
  accrualModel: 'IMMEDIATE',
  resetMonth: 1,
  carryoverMax: 0,
  proRateByPartTime: false,
  isPerEpisode: false,
  minAge: null,
  description: null,
  fullDayOnly: true,
  effectiveFrom: '2026-04-01',
  effectiveTo: null,
  version: 4,
}

type Call = { url: string; method: string; body: Record<string, unknown> | undefined }
let calls: Call[] = []
let server: Omit<typeof draftConfig, 'entitlements'> & { entitlements: unknown[] }

beforeEach(() => {
  calls = []
  server = { ...draftConfig, entitlements: [] }
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    const body = typeof init?.body === 'string' ? JSON.parse(init.body) : undefined
    calls.push({ url, method, body })
    let status = 200
    let answer: unknown = url.endsWith('/AC/OK24') ? [] : server
    if (url.includes('/entitlements')) {
      if (method === 'POST') { server = { ...server, entitlements: [quota] }; status = 201; answer = quota }
      if (method === 'PUT') { server = { ...server, entitlements: [{ ...quota, annualQuota: 3, version: 5 }] }; answer = quota }
      if (method === 'DELETE') { server = { ...server, entitlements: [] }; status = 204 }
    } else if (method === 'PUT') {
      server = { ...server, ...body, version: server.version + 1 }
    }
    return {
      ok: status < 300,
      status,
      headers: new Headers(method === 'GET' ? { ETag: `"${server.version}"` } : {}),
      json: async () => answer,
      text: async () => JSON.stringify(answer),
    }
  })
})

async function renderEditor() {
  renderWithCalendar('2026-11-12',
    <MemoryRouter initialEntries={[`/global/overenskomster/${CONFIG_ID}`]}>
      <Link to="/elsewhere">Sidemenu</Link>
      <Routes>
        <Route path="/global/overenskomster/:configId" element={<AgreementConfigEditor />} />
        <Route path="/global/overenskomster" element={<p>Listen</p>} />
        <Route path="/elsewhere" element={<p>Andet sted</p>} />
      </Routes>
    </MemoryRouter>,
  )
  await screen.findByText('AC / OK24')
}

const eveningRate = () => {
  const el = document.getElementById('ac-eveningRate')
  if (!(el instanceof HTMLInputElement)) throw new Error('no evening rate input')
  return el
}
const type = (value: string) => fireEvent.change(eveningRate(), { target: { value } })
const button = (name: string) => screen.getByRole('button', { name })
const writes = () => calls.filter((c) => c.method !== 'GET')

describe('AC-10: Publicer with unsaved edits', () => {
  it('sends nothing and says why; after Gem it publishes', async () => {
    await renderEditor()
    type('2')
    fireEvent.click(button('Publicer'))

    expect(screen.getByRole('alert').textContent).toContain('ikke er gemt')
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(writes()).toEqual([])

    fireEvent.click(button('Gem'))
    await screen.findByText('Konfiguration gemt')
    await screen.findByText('AC / OK24')
    fireEvent.click(button('Publicer'))
    const dialog = await screen.findByRole('dialog')
    const confirm = within(dialog).getByRole('button', { name: 'Publicer' }) as HTMLButtonElement
    await waitFor(() => expect(confirm.disabled).toBe(false))
    fireEvent.click(confirm)

    await waitFor(() => expect(writes().map((c) => c.url.split('/').pop())).toContain('publish'))
  })

  it('an edit typed while the publish dialog is open is not published over', async () => {
    await renderEditor()
    fireEvent.click(button('Publicer'))
    const dialog = await screen.findByRole('dialog')
    type('2')
    const confirm = within(dialog).getByRole('button', { name: 'Publicer' }) as HTMLButtonElement
    await waitFor(() => expect(confirm.disabled).toBe(false))
    fireEvent.click(confirm)

    expect(screen.getByRole('alert').textContent).toContain('ikke er gemt')
    expect(writes()).toEqual([])
  })
})

describe('AC-11: an emptied number in the agreement', () => {
  it('stays empty, is marked and blocks Gem; a typed 0 is saved', async () => {
    await renderEditor()
    type('')

    expect(eveningRate().value).toBe('')
    expect(eveningRate().getAttribute('aria-invalid')).toBe('true')
    expect(eveningRate()).toHaveAccessibleDescription('Udfyld et tal (0 er tilladt).')
    expect((button('Gem') as HTMLButtonElement).disabled).toBe(true)
    fireEvent.click(button('Gem'))
    expect(writes()).toEqual([])

    type('0')
    expect(eveningRate().getAttribute('aria-invalid')).toBeNull()
    fireEvent.click(button('Gem'))
    await waitFor(() => expect(writes().length).toBe(1))
    expect(writes()[0].body).toHaveProperty('eveningRate', 0)
  })
})

describe('AC-12: a quota change keeps unsaved edits', () => {
  it('adding', async () => {
    await renderEditor()
    type('2')
    fireEvent.click(button('Tilfoej berettigelse'))
    fireEvent.click(button('Opret'))
    await screen.findByRole('cell', { name: 'Omsorgsdag' })
    expect(eveningRate().value).toBe('2')
    expect(screen.getByText('Berettigelse oprettet')).toBeInTheDocument()
  })

  it('changing', async () => {
    server = { ...server, entitlements: [quota] }
    await renderEditor()
    type('2')
    fireEvent.click(button('Rediger'))
    fireEvent.click(within(document.querySelector('form') as HTMLFormElement).getByRole('button', { name: 'Gem' }))
    await screen.findByRole('cell', { name: '3' })
    expect(eveningRate().value).toBe('2')
  })

  it('removing', async () => {
    server = { ...server, entitlements: [quota] }
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    await renderEditor()
    type('2')
    fireEvent.click(button('Slet'))
    await screen.findByText('Ingen berettigelser konfigureret for denne overenskomst')
    expect(eveningRate().value).toBe('2')
  })

  it('the reload after a quota change does not take over the agreement version', async () => {
    await renderEditor()
    type('2')
    // Another administrator saves the agreement meanwhile.
    server = { ...server, version: 9 }
    fireEvent.click(button('Tilfoej berettigelse'))
    fireEvent.click(button('Opret'))
    await screen.findByRole('cell', { name: 'Omsorgsdag' })
    fireEvent.click(button('Gem'))
    await waitFor(() => expect(writes().filter((c) => c.method === 'PUT').length).toBe(1))
    const put = mockFetch.mock.calls.find(([, init]) => init?.method === 'PUT')
    expect(put?.[1]?.headers['If-Match']).toBe('"3"')
  })
})

describe('leaving with unsaved edits asks first', () => {
  it.each([['button', 'Tilbage', 'Listen'], ['link', 'Sidemenu', 'Andet sted']] as const)(
    'by %s: stay keeps the edit, leave goes on', async (role, name, target) => {
      await renderEditor()
      type('2')
      fireEvent.click(screen.getByRole(role, { name }))
      fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Bliv på siden' }))
      expect(screen.queryByRole('dialog')).toBeNull()
      expect(screen.queryByText(target)).toBeNull()
      expect(eveningRate().value).toBe('2')

      fireEvent.click(screen.getByRole(role, { name }))
      fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Forlad uden at gemme' }))
      expect(await screen.findByText(target)).toBeInTheDocument()
    })

  it('without edits nothing is asked', async () => {
    await renderEditor()
    fireEvent.click(screen.getByRole('link', { name: 'Sidemenu' }))
    expect(await screen.findByText('Andet sted')).toBeInTheDocument()
  })

  it('closing or reloading the tab asks, only with edits', async () => {
    await renderEditor()
    const unload = () => {
      const e = new Event('beforeunload', { cancelable: true })
      window.dispatchEvent(e)
      return e.defaultPrevented
    }
    expect(unload()).toBe(false)
    type('2')
    expect(unload()).toBe(true)
  })

  it('Log ud is told that something is not saved', async () => {
    await renderEditor()
    const flushed = async () => {
      const held = flushAndLock()
      const answer = await held.answer
      held.release()
      return answer
    }
    expect((await flushed()).outcome).toBe('saved')
    type('2')
    const dirty = await flushed()
    expect(dirty.outcome).not.toBe('saved')
    // Fable W4 (a): the real editor names what is unsaved, so "Log ud" says the right sentence.
    expect(dirty.kinds).toEqual(['agreement'])
  })

  it('the archive dialog says that the edits are lost', async () => {
    await renderEditor()
    type('2')
    fireEvent.click(button('Arkiver'))
    expect((await screen.findByRole('dialog')).textContent).toContain('ikke er gemt')
  })
})
