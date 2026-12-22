// The add dialog offers only the types without a quota: the server holds one open row per type
// (index idx_ec_natural_key_open), and the section lists the open rows.
import { describe, it, expect, vi } from 'vitest'
import { render, screen, fireEvent } from '@testing-library/react'
import { EntitlementSection, type Entitlement } from '../EntitlementSection'

const row = (entitlementType: string): Entitlement => ({
  configId: `e-${entitlementType}`,
  entitlementType,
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
  version: 1,
})

const section = (types: string[]) =>
  render(
    <EntitlementSection configId="cfg-1" entitlements={types.map(row)} readOnly={false} onRefresh={vi.fn()} />,
  )

describe('the add dialog', () => {
  it('leaves out the types that have a row and starts on the first free one, with its month', () => {
    const onDirtyChange = vi.fn()
    render(
      <EntitlementSection configId="cfg-1" entitlements={[row('VACATION'), row('CARE_DAY')]} readOnly={false}
        onRefresh={vi.fn()} onDirtyChange={onDirtyChange} />,
    )
    fireEvent.click(screen.getByRole('button', { name: 'Tilfoej berettigelse' }))
    const type = screen.getByLabelText(/^Type/) as HTMLSelectElement
    expect([...type.options].map((o) => o.value)).toEqual(['SPECIAL_HOLIDAY', 'CHILD_SICK', 'SENIOR_DAY'])
    expect(type.value).toBe('SPECIAL_HOLIDAY')
    expect((screen.getByLabelText(/^Nulstillingsmaaned/) as HTMLSelectElement).value).toBe('1')
    // Untouched: not an unsaved edit.
    expect(onDirtyChange).not.toHaveBeenCalledWith(true)
  })

  it('is not offered when every type has a row', () => {
    section(['VACATION', 'SPECIAL_HOLIDAY', 'CARE_DAY', 'CHILD_SICK', 'SENIOR_DAY'])
    expect(screen.queryByRole('button', { name: 'Tilfoej berettigelse' })).toBeNull()
  })
})
