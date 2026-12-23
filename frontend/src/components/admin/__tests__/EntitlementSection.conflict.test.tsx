// The three quota writes never ask for a page reload, and their refusals are Danish
// (Step 5a on TASK-15231).
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, fireEvent, waitFor } from '@testing-library/react'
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

const CONFLICT = 'Kvoterne er ændret i mellemtiden og er hentet igen. Åbn rækken igen.'
const NOT_STORED = 'Kvoten blev ikke gemt. Kvoterne er hentet igen.'

function answer(status: number, body: unknown) {
  mockFetch.mockResolvedValue({
    ok: status < 300,
    status,
    headers: new Headers(),
    json: async () => body,
    text: async () => JSON.stringify(body),
  })
}

function write(kind: 'create' | 'change' | 'delete') {
  const onRefresh = vi.fn(async () => true)
  render(<EntitlementSection configId="cfg-1" entitlements={[row]} readOnly={false} onRefresh={onRefresh} />)
  const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))
  if (kind === 'create') { click('Tilfoej berettigelse'); click('Opret') }
  if (kind === 'change') { click('Rediger'); click('Gem') }
  if (kind === 'delete') click('Slet')
  return onRefresh
}

beforeEach(() => {
  mockFetch.mockReset()
  vi.spyOn(window, 'confirm').mockReturnValue(true)
})

describe('a conflict re-reads the quotas', () => {
  it.each(
    [404, 409, 412],
  )('delete answered %i', async (status) => {
    answer(status, { error: 'whatever the server says' })
    const onRefresh = write('delete')
    expect(await screen.findByText(CONFLICT)).toBeInTheDocument()
    expect(onRefresh).toHaveBeenCalledTimes(1)
    expect(screen.queryByRole('heading', { level: 2 })).toBeNull()
  })

  it.each(
    (['create', 'change'] as const).flatMap((k) => [404, 409, 412].map((s) => [k, s] as const)),
  )('%s answered %i keeps the dialog', async (kind, status) => {
    answer(status, { error: 'whatever the server says' })
    const onRefresh = write(kind)
    // Said in the section and in the dialog.
    expect(await screen.findAllByText(NOT_STORED)).toHaveLength(2)
    expect(onRefresh).toHaveBeenCalledTimes(1)
    expect(screen.getByRole('heading', { level: 2 })).toBeInTheDocument()
  })

  it('after a successful write whose re-read fails, the re-read is offered again', async () => {
    answer(200, row)
    const results = [false, true]
    const onRefresh = vi.fn(async () => results.shift() ?? true)
    render(<EntitlementSection configId="cfg-1" entitlements={[row]} readOnly={false} onRefresh={onRefresh} />)
    fireEvent.click(screen.getByRole('button', { name: 'Rediger' }))
    fireEvent.click(screen.getByRole('button', { name: 'Gem' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(screen.queryByRole('alert')).toBeNull())
    expect(onRefresh).toHaveBeenCalledTimes(2)
  })
})

describe('the other refusals are Danish', () => {
  it.each([
    [422, { error: 'CARE_DAY and SENIOR_DAY entitlement configs must carry full_day_only = true', suppliedFullDayOnly: false }, 'Omsorgsdage og seniordage holdes som hele dage.'],
    [422, { error: 'reset_month and accrual_model are agreement-defining', immutable: ['reset_month'] }, 'Nulstillingsmåned og akkumuleringsmodel kan ikke ændres.'],
    [422, { error: 'effective_from must equal today', suppliedEffectiveFrom: '2026-01-01' }, 'Kvoten kan kun ændres med virkning fra i dag.'],
    [400, { error: 'Cannot supersede' }, 'Kvoten blev afvist (HTTP 400).'],
    [403, 'boom', 'Kvoten blev afvist (HTTP 403).'],
  ])('%i %o', async (status, body, sentence) => {
    answer(status, body)
    write('change')
    expect((await screen.findAllByText(sentence)).length).toBeGreaterThan(0)
  })
})

describe('the dialog while its save is out', () => {
  it.each([200, 400, 412, 500])('its fields are locked, and released on a %i', async (status) => {
    let release: () => void = () => {}
    const held = new Promise<void>((r) => { release = r })
    mockFetch.mockImplementation(async () => {
      await held
      const body = status === 200 ? row : { error: 'x' }
      return { ok: status === 200, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) }
    })
    render(<EntitlementSection configId="cfg-1" entitlements={[row]} readOnly={false} onRefresh={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: 'Rediger' }))
    fireEvent.click(screen.getByRole('button', { name: 'Gem' }))
    await waitFor(() => expect(screen.getByLabelText(/^Aarlig kvote/)).toBeDisabled())
    expect(screen.getByLabelText(/^Maks overfoersel/)).toBeDisabled()
    expect(screen.getByLabelText('Beskrivelse')).toBeDisabled()
    expect(screen.getByLabelText('Pro-rata for deltid')).toBeDisabled()

    release()
    // Released: a dialog still open is editable, a closed one leaves the row buttons usable.
    await waitFor(() => expect(screen.getByRole('button', { name: 'Rediger' })).toBeEnabled())
    if (status === 200) expect(screen.queryByLabelText(/^Aarlig kvote/)).toBeNull()
    else expect(screen.getByLabelText(/^Aarlig kvote/)).toBeEnabled()
  })
})

describe('a type deleted today', () => {
  it('says so and blames no other user', async () => {
    answer(412, { error: 'Concurrency precondition failed', code: 'quota_type_closed_today' })
    write('create')
    expect((await screen.findByRole('alert')).textContent)
      .toBe('Typen er slettet i dag og kan først oprettes igen i morgen.')
    expect(screen.queryByRole('heading', { level: 2 })).toBeNull()
  })
})

describe('the version the dialog was opened with', () => {
  it("a newer one in the list is shown first, and sent only when chosen", async () => {
    answer(412, { error: 'Concurrency precondition failed' })
    const onRefresh = vi.fn(async () => true)
    const props = { configId: 'cfg-1', readOnly: false, onRefresh }
    const view = render(<EntitlementSection {...props} entitlements={[row]} />)
    fireEvent.click(screen.getByRole('button', { name: 'Rediger' }))
    view.rerender(<EntitlementSection {...props} entitlements={[{ ...row, annualQuota: 9, version: 5 }]} />)
    expect(screen.queryByRole('button', { name: 'Gem' })).toBeNull()
    expect(screen.getByRole('group', { name: 'Gemt nu' })).toHaveTextContent('Aarlig kvote: 9')
    expect(mockFetch).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Gem mine i stedet' }))
    await waitFor(() => expect(mockFetch).toHaveBeenCalledTimes(1))
    expect(mockFetch.mock.calls[0][1].headers['If-Match']).toBe('"5"')
  })
})

describe('a refusal no new try can help', () => {
  it('the agreement is gone: says so, offers nothing and does not re-read', async () => {
    answer(404, { error: 'Agreement config not found' })
    const onRefresh = write('change')
    expect((await screen.findByRole('alert')).textContent).toBe('Overenskomsten findes ikke længere.')
    expect(onRefresh).not.toHaveBeenCalled()
    expect(screen.queryByRole('button', { name: 'Prøv igen' })).toBeNull()
  })
})

describe('focus after a refusal that leaves the dialog open', () => {
  it.each([['Rediger', 'Gem'], ['Tilfoej berettigelse', 'Opret']])('%s: it returns to the field it was on', async (open, save) => {
    let release: () => void = () => {}
    const held = new Promise<void>((r) => { release = r })
    mockFetch.mockImplementation(async () => {
      await held
      const body = { error: 'x' }
      return { ok: false, status: 400, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) }
    })
    render(<EntitlementSection configId="cfg-1" entitlements={[row]} readOnly={false} onRefresh={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: open }))
    const field = screen.getByLabelText(/^Aarlig kvote/) as HTMLInputElement
    field.focus()
    // Enter in the field submits the dialog.
    fireEvent.click(screen.getByRole('button', { name: save }))
    await waitFor(() => expect(field).toBeDisabled())
    // A browser drops the focus of a control that becomes disabled; jsdom ignores blur() on one.
    const fields = field.closest('fieldset') as HTMLFieldSetElement
    fields.disabled = false
    field.blur()
    fields.disabled = true
    expect(document.activeElement).toBe(document.body)

    release()
    await waitFor(() => expect(field).toBeEnabled())
    expect(document.activeElement).toBe(field)
  })
})
