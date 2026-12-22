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

const CONFLICT = 'Kvoterne er ændret af en anden og er hentet igen. Åbn rækken igen.'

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
    (['create', 'change', 'delete'] as const).flatMap((k) => [404, 409, 412].map((s) => [k, s] as const)),
  )('%s answered %i', async (kind, status) => {
    answer(status, { error: 'whatever the server says' })
    const onRefresh = write(kind)
    expect((await screen.findByRole('alert')).textContent).toBe(CONFLICT)
    expect(onRefresh).toHaveBeenCalledTimes(1)
    expect(screen.queryByRole('heading', { level: 2 })).toBeNull()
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
    [400, { error: 'Cannot supersede' }, 'Kvoten blev afvist (HTTP 400). Prøv igen.'],
    [500, 'boom', 'Kvoten blev afvist (HTTP 500). Prøv igen.'],
  ])('%i %o', async (status, body, sentence) => {
    answer(status, body)
    write('change')
    expect((await screen.findAllByText(sentence)).length).toBeGreaterThan(0)
  })
})
