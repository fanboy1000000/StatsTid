// What the editor does while a request is out, with a half-edited quota row, on a quota conflict
// and with the server's refusals (Step 5a on TASK-15231).
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, waitFor, fireEvent, within, act } from '@testing-library/react'
import { MemoryRouter, Routes, Route, Link } from 'react-router'
import { AgreementConfigEditor } from '../AgreementConfigEditor'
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

type Answer = { status: number; body: unknown }
let server: Record<string, unknown> & { version: number }
/** Answers the next write instead of the default; a promise holds it. */
let next: ((url: string, method: string) => Answer | Promise<Answer> | undefined) | null
let writes: { url: string; method: string; headers: Record<string, string> }[]

beforeEach(() => {
  server = { ...draftConfig, entitlements: [quota] }
  next = null
  writes = []
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    let answer: Answer = { status: 200, body: url.endsWith('/AC/OK24') ? [] : server }
    if (method !== 'GET') {
      writes.push({ url, method, headers: init?.headers as Record<string, string> })
      const given = await next?.(url, method)
      if (given) answer = given
      else if (method === 'PUT') {
        server = { ...server, ...JSON.parse(String(init?.body)), version: server.version + 1 }
        answer = { status: 200, body: server }
      }
    }
    return {
      ok: answer.status < 300,
      status: answer.status,
      headers: new Headers(method === 'GET' ? { ETag: `"${server.version}"` } : {}),
      json: async () => answer.body,
      text: async () => JSON.stringify(answer.body),
    }
  })
})

function held() {
  let release: (a?: Answer) => void = () => {}
  const promise = new Promise<Answer | undefined>((r) => { release = r })
  return { promise: promise as Promise<Answer>, release }
}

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

const input = (key: string) => document.getElementById(`ac-${key}`) as HTMLInputElement
const type = (value: string, key = 'eveningRate') => fireEvent.change(input(key), { target: { value } })
const button = (name: string) => screen.getByRole('button', { name }) as HTMLButtonElement
const unload = () => {
  const e = new Event('beforeunload', { cancelable: true })
  window.dispatchEvent(e)
  return e.defaultPrevented
}
const editQuota = () => {
  fireEvent.click(button('Rediger'))
  fireEvent.change(screen.getByLabelText(/^Aarlig kvote/), { target: { value: '7' } })
}
const quotaDialog = () => screen.queryByRole('heading', { name: 'Rediger berettigelse' })

describe('while a save or publish is out, the fields are locked', () => {
  it('a held save: locked, then open again with the focus back, and Publicer sends the new version', async () => {
    await renderEditor()
    type('2')
    const hold = held()
    next = () => hold.promise
    const gem = button('Gem')
    gem.focus()
    fireEvent.click(gem)
    await waitFor(() => expect(input('eveningRate')).toBeDisabled())
    expect(document.getElementById('ac-description')).toBeDisabled()
    expect(document.getElementById('hasOvertime')).toBeDisabled()
    expect(button('Publicer')).toBeDisabled()
    // A browser drops the focus of a button that becomes disabled; jsdom does so only if asked, and
    // ignores blur() on a disabled element.
    gem.disabled = false
    gem.blur()
    gem.disabled = true
    expect(document.activeElement).toBe(document.body)

    next = null
    server = { ...server, eveningRate: 2, version: 4 }
    await act(async () => hold.release({ status: 200, body: server }))
    await waitFor(() => expect(input('eveningRate')).toBeEnabled())
    expect(document.activeElement).toBe(button('Gem'))
    expect(input('eveningRate').value).toBe('2')

    fireEvent.click(button('Publicer'))
    const confirm = within(await screen.findByRole('dialog')).getByRole('button', { name: 'Publicer' })
    await waitFor(() => expect(confirm).toBeEnabled())
    fireEvent.click(confirm)
    await waitFor(() => expect(writes[writes.length - 1]?.url).toContain('/publish'))
    expect(writes[writes.length - 1]?.headers['If-Match']).toBe('"4"')
  })

  it('a held and then failed save: the edit stays and Publicer is refused', async () => {
    await renderEditor()
    type('2')
    const hold = held()
    next = () => hold.promise
    fireEvent.click(button('Gem'))
    await waitFor(() => expect(input('eveningRate')).toBeDisabled())
    await act(async () => hold.release({ status: 500, body: { error: 'boom' } }))
    await waitFor(() => expect(input('eveningRate')).toBeEnabled())
    expect(input('eveningRate').value).toBe('2')

    fireEvent.click(button('Publicer'))
    expect(screen.getByRole('alert').textContent).toContain('ikke er gemt')
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(writes.length).toBe(1)
  })

  it('a held publish locks the fields, also after its dialog is closed', async () => {
    await renderEditor()
    const hold = held()
    next = () => hold.promise
    fireEvent.click(button('Publicer'))
    const dialog = await screen.findByRole('dialog')
    const confirm = within(dialog).getByRole('button', { name: 'Publicer' })
    await waitFor(() => expect(confirm).toBeEnabled())
    fireEvent.click(confirm)
    await waitFor(() => expect(input('eveningRate')).toBeDisabled())
    fireEvent.click(within(dialog).getByRole('button', { name: 'Annuller' }))
    expect(input('eveningRate')).toBeDisabled()
    await act(async () => hold.release({ status: 200, body: {} }))
    await waitFor(() => expect(input('eveningRate')).toBeEnabled())
  })
})

describe('a half-edited quota row is an unsaved edit', () => {
  it.each([['button', 'Tilbage'], ['link', 'Sidemenu']] as const)('leaving by %s asks', async (role, name) => {
    await renderEditor()
    editQuota()
    fireEvent.click(screen.getByRole(role, { name }))
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Bliv på siden' }))
    expect(quotaDialog()).not.toBeNull()
    expect((screen.getByLabelText(/^Aarlig kvote/) as HTMLInputElement).value).toBe('7')
  })

  it('tab close asks; Publicer and Arkiver say so', async () => {
    await renderEditor()
    expect(unload()).toBe(false)
    editQuota()
    expect(unload()).toBe(true)

    fireEvent.click(button('Publicer'))
    expect(screen.getByRole('alert').textContent).toContain('En kvote er ikke gemt')
    expect(screen.queryByRole('dialog')).toBeNull()

    fireEvent.click(button('Arkiver'))
    expect((await screen.findByRole('dialog')).textContent).toContain('ikke er gemt')
    expect(writes).toEqual([])
  })

  it('a click beside the dialog closes an untouched one only', async () => {
    await renderEditor()
    const beside = () => {
      const overlay = screen.getByRole('heading', { name: 'Rediger berettigelse' }).parentElement?.parentElement
      fireEvent.click(overlay as HTMLElement)
    }
    fireEvent.click(button('Rediger'))
    expect(unload()).toBe(false)
    beside()
    expect(quotaDialog()).toBeNull()

    editQuota()
    beside()
    expect(quotaDialog()).not.toBeNull()

    fireEvent.click(button('Annuller'))
    expect(quotaDialog()).toBeNull()
    expect(unload()).toBe(false)
  })

  it('cloning asks first', async () => {
    server = { ...server, status: 'ACTIVE' }
    await renderEditor()
    editQuota()
    fireEvent.click(button('Klon som kladde'))
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Bliv på siden' }))
    expect(writes).toEqual([])

    next = () => ({ status: 201, body: { ...server, status: 'DRAFT' } })
    fireEvent.click(button('Klon som kladde'))
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Forlad uden at gemme' }))
    await waitFor(() => expect(writes.map((w) => w.url.split('/').pop())).toEqual(['clone']))
  })
})

describe('a quota conflict keeps the agreement edits', () => {
  it('reads the quotas again and says so', async () => {
    await renderEditor()
    type('2')
    editQuota()
    next = () => {
      server = { ...server, entitlements: [{ ...quota, annualQuota: 9, version: 5 }] }
      return { status: 412, body: { error: 'Concurrency precondition failed' } }
    }
    fireEvent.click(within(document.querySelector('form') as HTMLFormElement).getByRole('button', { name: 'Gem' }))
    expect(await screen.findByRole('group', { name: 'Gemt nu' })).toHaveTextContent('Aarlig kvote: 9')
    expect(screen.getByRole('cell', { name: '9' })).toBeInTheDocument()
    expect(quotaDialog()).not.toBeNull()
    expect(input('eveningRate').value).toBe('2')
  })

  it('a failed re-read can be tried again on the spot', async () => {
    await renderEditor()
    type('2')
    editQuota()
    next = () => ({ status: 404, body: { error: 'Entitlement config not found' } })
    const answer = mockFetch.getMockImplementation()!
    let failReads = true
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if ((init?.method ?? 'GET') === 'GET' && failReads) throw new Error('offline')
      return answer(url, init)
    })
    fireEvent.click(within(document.querySelector('form') as HTMLFormElement).getByRole('button', { name: 'Gem' }))
    await screen.findAllByText(/kunne ikke hentes igen/)
    failReads = false
    // Offered in the section and in the open dialog.
    fireEvent.click(screen.getAllByRole('button', { name: 'Prøv igen' })[0])
    await screen.findAllByText('Kvoten blev ikke gemt. Kvoterne er hentet igen.')
    expect(screen.queryByRole('button', { name: 'Prøv igen' })).toBeNull()
    expect(input('eveningRate').value).toBe('2')
  })
})

describe("the agreement's own numbers", () => {
  it.each([
    ['weeklyNormHours', 'Udfyld et tal over 0.'],
    ['annualNormHours', 'Udfyld et tal over 0.'],
    ['eveningRate', 'Udfyld et tal (0 er tilladt).'],
    ['eveningStart', 'Udfyld et tal (0 er tilladt).'],
  ])('the hint fits %s', async (key, hint) => {
    await renderEditor()
    type('', key)
    expect(input(key)).toHaveAccessibleDescription(hint)
  })

  it('the blocked Gem is announced by a region that is always there', async () => {
    await renderEditor()
    const region = screen.getByRole('status')
    expect(region.textContent).toBe('')
    type('')
    expect(screen.getByRole('status')).toBe(region)
    expect(region.textContent).toContain('Gem er spærret')
  })

  it.each([
    [400, 'WeeklyNormHours must be > 0 and <= 50', 'Ugentlige normtimer skal være over 0 og højst 50.'],
    [400, 'AnnualNormHours must be > 0', 'Årlige normtimer skal være over 0.'],
    [400, 'Supplement rates must be >= 0', 'Tillægssatser kan ikke være negative.'],
    [400, 'Rates must be >= 0', 'Satser kan ikke være negative.'],
    [400, 'CallInMinimumHours must be >= 0', 'Minimumstimer ved tilkald kan ikke være negative.'],
    [400, 'EveningStart must be 0-23', 'Aftentillæggets start skal være en time fra 0 til 23.'],
    [400, 'EveningEnd must be 0-23', 'Aftentillæggets slut skal være en time fra 0 til 23.'],
    [400, 'NightStart must be 0-23', 'Nattillæggets start skal være en time fra 0 til 23.'],
    [400, 'NightEnd must be 0-23', 'Nattillæggets slut skal være en time fra 0 til 23.'],
    [409, 'Only DRAFT configs can be updated', 'Kun en kladde kan ændres. Genindlæs siden.'],
  ])('a refused save (%i %s) is explained in Danish', async (status, error, sentence) => {
    await renderEditor()
    type('2')
    next = () => ({ status, body: { error } })
    fireEvent.click(button('Gem'))
    expect((await screen.findByRole('alert')).textContent).toBe(sentence)
  })
})
