// The agreement's quota dialogs (AC-11, AC-14, C6): emptied numbers, Danish refusals,
// vacation's start month and the read-only note.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, fireEvent, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { EntitlementSection, type Entitlement } from '../EntitlementSection'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const row: Entitlement = {
  configId: 'e-1',
  entitlementType: 'CARE_DAY',
  agreementCode: 'AC',
  okVersion: 'OK24',
  annualQuota: 2,
  accrualModel: 'IMMEDIATE',
  resetMonth: 1,
  carryoverMax: 1,
  proRateByPartTime: false,
  isPerEpisode: false,
  minAge: null,
  description: null,
  fullDayOnly: true,
  effectiveFrom: '2026-04-01',
  effectiveTo: null,
  version: 4,
}

function answer(status: number, body: unknown) {
  mockFetch.mockResolvedValue({
    ok: status < 300,
    status,
    headers: new Headers(),
    json: async () => body,
    text: async () => JSON.stringify(body),
  })
}

function renderSection(rows: Entitlement[] = [row], readOnly = false, onRefresh = vi.fn()) {
  render(
    <MemoryRouter>
      <EntitlementSection configId="cfg-1" entitlements={rows} readOnly={readOnly} onRefresh={onRefresh} />
    </MemoryRouter>,
  )
  return onRefresh
}

const sent = () => mockFetch.mock.calls.map(([, init]) => JSON.parse(init.body))
const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))
const set = (label: RegExp, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } })

beforeEach(() => {
  mockFetch.mockReset()
  answer(200, row)
})

describe('AC-11: an emptied quota', () => {
  it.each([
    ['Tilfoej berettigelse', 'Opret', /^Aarlig kvote/],
    ['Tilfoej berettigelse', 'Opret', /^Maks overfoersel/],
    ['Rediger', 'Gem', /^Aarlig kvote/],
    ['Rediger', 'Gem', /^Maks overfoersel/],
  ] as const)('%s: %s is blocked, the field is marked, a typed 0 is sent (%s)', async (open, save, label) => {
    renderSection()
    click(open)
    set(label, '')
    const input = screen.getByLabelText(label)
    expect(input.getAttribute('aria-invalid')).toBe('true')
    expect(input).toHaveAccessibleDescription('Udfyld et tal (0 er tilladt).')
    expect((screen.getByRole('button', { name: save }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.submit(input.closest('form') as HTMLFormElement)
    expect(mockFetch).not.toHaveBeenCalled()

    set(label, '0')
    click(save)
    await waitFor(() => expect(mockFetch).toHaveBeenCalledTimes(1))
    expect(sent()[0]).toHaveProperty(label.source.includes('kvote') ? 'annualQuota' : 'carryoverMax', 0)
  })
})

describe('AC-14: a refused number has its own Danish sentence', () => {
  it.each([
    [400, { error: 'AnnualQuota must be >= 0' }, 'Årlig kvote kan ikke være negativ.'],
    [400, { error: 'CarryoverMax must be >= 0' }, 'Maks. overførsel kan ikke være negativ.'],
    [400, { error: 'ResetMonth must be between 1 and 12' }, 'Nulstillingsmåneden skal være mellem 1 og 12.'],
    [400, { error: 'MinAge must be >= 0' }, 'Min. alder kan ikke være negativ.'],
    [422, { error: 'VACATION reset_month must be 9 (x).', suppliedResetMonth: 1 }, 'Ferie skal nulstilles i september (ferieåret går fra 1. september til 31. august).'],
  ])('%s %o', async (status, body, sentence) => {
    answer(status, body)
    renderSection()
    click('Rediger')
    set(/^Aarlig kvote/, '-5')
    click('Gem')
    expect((await screen.findAllByText(sentence)).length).toBeGreaterThan(0)
    expect(sent()[0]).toHaveProperty('annualQuota', -5)
  })
})

describe('vacation starts in September', () => {
  it('a new vacation quota is sent with month 9, another type with 1', async () => {
    renderSection([])
    click('Tilfoej berettigelse')
    expect((screen.getByLabelText(/^Nulstillingsmaaned/) as HTMLSelectElement).value).toBe('9')
    set(/^Type/, 'CARE_DAY')
    expect((screen.getByLabelText(/^Nulstillingsmaaned/) as HTMLSelectElement).value).toBe('1')
    set(/^Type/, 'VACATION')
    click('Opret')
    await waitFor(() => expect(mockFetch).toHaveBeenCalledTimes(1))
    expect(sent()[0]).toHaveProperty('resetMonth', 9)
  })
})

describe('C6: who may edit the quotas', () => {
  it('a read-only section says where the quotas are edited, not the old shared-key reason', () => {
    renderSection([row], true)
    expect(screen.getByText(/Skrivebeskyttet/).textContent).toBe(
      'Skrivebeskyttet: kvoter redigeres på overenskomstens aktive version, eller på en kladde, når ingen er aktiv. En arkiveret version kan ikke redigeres.')
  })

  it('another 409 does not claim that the quotas are read-only', async () => {
    answer(409, { error: 'An open entitlement config already exists for this natural key; use PUT to edit.' })
    renderSection([])
    click('Tilfoej berettigelse')
    click('Opret')
    expect((await screen.findAllByText(/findes allerede eller er lukket/)).length).toBeGreaterThan(0)
    expect(screen.queryByRole('link')).toBeNull()
  })

  it.each([['Rediger'], ['Slet']])('%s: a 409 shows the reason, links the active version and reads the quotas again', async (open) => {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    const message = 'Kvoterne kan kun redigeres på den aktive version af overenskomsten.'
    answer(409, { error: 'entitlements_read_only', activeConfigId: 'act-1', message })
    const onRefresh = renderSection()
    click(open)
    if (open === 'Rediger') click('Gem')
    expect(await screen.findByText(message, { exact: false })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Gå til den aktive version' }).getAttribute('href'))
      .toBe('/global/overenskomster/act-1')
    expect(screen.queryByRole('heading', { name: 'Rediger berettigelse' })).toBeNull()
    expect(onRefresh).toHaveBeenCalled()
  })
})
