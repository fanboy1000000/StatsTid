// S152 ruling 102 — after a conflict, or an unknown write that was stored, the quota dialog keeps
// what was typed, shows the stored quota beside it and sends on a newer version only when chosen.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { render, screen, fireEvent, waitFor, within, act } from '@testing-library/react'
import { useState } from 'react'
import { EntitlementSection, type Entitlement } from '../EntitlementSection'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const row: Entitlement = {
  configId: 'e-1', entitlementType: 'CARE_DAY', agreementCode: 'AC', okVersion: 'OK24', annualQuota: 2,
  accrualModel: 'IMMEDIATE', resetMonth: 1, carryoverMax: 1, proRateByPartTime: false,
  isPerEpisode: false, minAge: null, description: null, fullDayOnly: true,
  effectiveFrom: '2026-04-01', effectiveTo: null, version: 4,
}

/** What the server holds; a refresh shows it. */
let stored: Entitlement[]
let refresh: () => Promise<boolean>
let view: (rows: Entitlement[]) => void

function Harness({ initial }: { initial: Entitlement[] }) {
  const [rows, setRows] = useState(initial)
  view = setRows
  return (
    <EntitlementSection
      configId="cfg-1" entitlements={rows} readOnly={false}
      onRefresh={async () => {
        const ok = await refresh()
        if (ok) setRows(stored)
        return ok
      }}
    />
  )
}

const response = (status: number, body: unknown) => ({
  ok: status < 300, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body),
})
const serve = (...answers: (() => unknown)[]) => {
  let n = 0
  mockFetch.mockImplementation(async () => answers[Math.min(n++, answers.length - 1)]())
}
const writes = () => mockFetch.mock.calls.map(([url, init]) => ({
  url: String(url), method: init.method as string,
  ifMatch: init.headers['If-Match'] as string | undefined,
  body: init.body ? JSON.parse(init.body) : undefined,
}))
const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))
const set = (label: RegExp, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } })
const quota = () => (screen.getByLabelText(/^Aarlig kvote/) as HTMLInputElement).value
const comparison = () => screen.findByRole('group', { name: 'Gemt nu' })

beforeEach(() => {
  mockFetch.mockReset()
  stored = [row]
  refresh = async () => true
})
afterEach(() => { vi.restoreAllMocks() })

function edit(value: string) {
  render(<Harness initial={[row]} />)
  click('Rediger')
  set(/^Aarlig kvote/, value)
  click('Gem')
}

describe('a change whose outcome was unknown, and then another', () => {
  const landed = () => { stored = [{ ...row, annualQuota: 9, version: 5 }]; return response(500, {}) }

  it('the stored quota is shown and the next value is sent only when chosen', async () => {
    serve(landed, () => response(200, { ...row, annualQuota: 10, version: 6 }))
    edit('9')
    expect(within(await comparison()).getByText('Aarlig kvote: 9')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Gem' })).toBeNull()
    set(/^Aarlig kvote/, '10')
    fireEvent.submit(screen.getByLabelText(/^Aarlig kvote/).closest('form') as HTMLFormElement)
    expect(writes()).toHaveLength(1)
    click('Gem mine i stedet')
    await waitFor(() => expect(writes()).toHaveLength(2))
    expect(writes()[1].ifMatch).toBe('"5"')
    expect(writes()[1].body.annualQuota).toBe(10)
    await waitFor(() => expect(screen.queryByRole('heading', { level: 2 })).toBeNull())
  })

  it('pressed before the quotas could be read, the conflict keeps what was typed', async () => {
    refresh = async () => false
    serve(landed, () => { refresh = async () => true; return response(412, {}) })
    edit('9')
    await screen.findAllByText(/kunne ikke hentes igen/)
    set(/^Aarlig kvote/, '10')
    click('Gem')
    await comparison()
    expect(writes()[1].ifMatch).toBe('"4"')
    expect(quota()).toBe('10')
    expect(document.body.textContent).not.toContain('af en anden')
  })
})

describe('a real change by a colleague', () => {
  const theirs = () => { stored = [{ ...row, annualQuota: 6, description: 'Aftalt', version: 5 }]; return response(412, {}) }

  it('keeps the typed quota beside theirs; keeping theirs writes nothing', async () => {
    serve(theirs)
    edit('9')
    const group = await comparison()
    expect(within(group).getByText('Aarlig kvote: 6')).toBeInTheDocument()
    expect(within(group).getByText('Beskrivelse: Aftalt')).toBeInTheDocument()
    expect(quota()).toBe('9')
    click('Behold det gemte')
    expect(screen.queryByRole('heading', { level: 2 })).toBeNull()
    expect(writes()).toHaveLength(1)
  })

  it('a quota that is gone says so and keeps what was typed', async () => {
    serve(() => { stored = []; return response(404, { error: 'Entitlement config not found' }) })
    edit('9')
    await screen.findByText(/Kvoten findes ikke længere/)
    expect(quota()).toBe('9')
    expect(screen.queryByRole('button', { name: 'Gem' })).toBeNull()
    click('Annuller')
    expect(screen.queryByRole('heading', { level: 2 })).toBeNull()
  })

  it.each([
    ['unknown, and was stored', 500],
    ['refused: the type already has one', 409],
  ])('a create that was %s: theirs is shown, and choosing changes that row', async (_name, status) => {
    stored = []
    serve(() => { stored = [{ ...row, annualQuota: 6, version: 1 }]; return response(status, {}) },
      () => response(200, { ...row, annualQuota: 7, version: 2 }))
    render(<Harness initial={[]} />)
    click('Tilfoej berettigelse')
    set(/^Type/, 'CARE_DAY')
    set(/^Aarlig kvote/, '7')
    click('Opret')
    expect(within(await comparison()).getByText('Aarlig kvote: 6')).toBeInTheDocument()
    expect(quota()).toBe('7')
    expect(screen.queryByRole('button', { name: 'Opret' })).toBeNull()
    fireEvent.submit(screen.getByLabelText(/^Aarlig kvote/).closest('form') as HTMLFormElement)
    expect(writes()).toHaveLength(1)
    click('Gem mine i stedet')
    await waitFor(() => expect(writes()).toHaveLength(2))
    expect(writes()[1]).toMatchObject({ method: 'PUT', ifMatch: '"1"' })
    expect(writes()[1].url).toContain('/entitlements/e-1')
    expect(writes()[1].body.annualQuota).toBe(7)
  })

  it.each([
    ['unknown, and was stored', 500],
    ['refused: the type already has one', 409],
  ])('a create with other fixed fields that was %s: the stored ones are sent and shown', async (_name, status) => {
    stored = []
    serve(() => { stored = [{ ...row, accrualModel: 'IMMEDIATE', resetMonth: 1, version: 1 }]; return response(status, {}) },
      () => response(500, {}))
    render(<Harness initial={[]} />)
    click('Tilfoej berettigelse')
    set(/^Type/, 'CARE_DAY')
    set(/^Akkumuleringsmodel/, 'MONTHLY_ACCRUAL')
    set(/^Nulstillingsmaaned/, '9')
    set(/^Aarlig kvote/, '7')
    click('Opret')
    await comparison()
    expect(writes()[0].body).toMatchObject({ accrualModel: 'MONTHLY_ACCRUAL', resetMonth: 9 })
    click('Gem mine i stedet')
    await waitFor(() => expect(writes()).toHaveLength(2))
    expect(writes()[1].body).toMatchObject({ accrualModel: 'IMMEDIATE', resetMonth: 1, annualQuota: 7 })
    expect((screen.getByLabelText(/^Akkumuleringsmodel/) as HTMLInputElement).value).toBe('Straks')
    expect((screen.getByLabelText(/^Nulstillingsmaaned/) as HTMLInputElement).value).toBe('Januar')
    expect(quota()).toBe('7')
  })

  it('nothing is compared while the save is out', async () => {
    serve(() => new Promise(() => {}))
    edit('9')
    act(() => view([{ ...row, annualQuota: 9, version: 5 }]))
    expect(screen.queryByRole('group', { name: 'Gemt nu' })).toBeNull()
    act(() => view([]))
    expect(screen.queryByText(/findes ikke længere/)).toBeNull()
  })
})

describe('the quotas are being read until they have been', () => {
  it.each([
    ['an unknown write', 500, 'Rediger'],
    ['a conflict', 412, 'Rediger'],
    ['a refused delete', 412, 'Slet'],
  ])('%s', async (_name, status, action) => {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    let answerRead: (ok: boolean) => void = () => {}
    refresh = () => new Promise<boolean>((r) => { answerRead = r })
    serve(() => response(status, {}))
    render(<Harness initial={[row]} />)
    click(action)
    if (action === 'Rediger') click('Gem')
    expect((await screen.findAllByText(/Kvoterne hentes igen\./)).length).toBeGreaterThan(0)
    expect(document.body.textContent).not.toContain('hentet igen')
    await act(async () => { answerRead(false) })
    expect(screen.getAllByText(/kunne ikke hentes igen/).length).toBeGreaterThan(0)
    expect(document.body.textContent).not.toContain('Kvoterne hentes igen.')
    expect(screen.getAllByRole('button', { name: 'Prøv igen' }).length).toBeGreaterThan(0)
  })
})
