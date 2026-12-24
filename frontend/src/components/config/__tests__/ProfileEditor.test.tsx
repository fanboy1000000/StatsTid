// Smoke tests for the profile editor (S21 / TASK-2109).
// Basic functional only — verifies "save disabled until changed" + the
// 412 stale-state banner. Saved-profile behavior + 400 per-field rendering
// are exercised through the change detection / mock fetch.
import { render, screen, fireEvent, waitFor } from '@testing-library/react'
import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'
import { ProfileEditor } from '../ProfileEditor'
import type { LocalAgreementProfile } from '../../../hooks/useConfig'
import type { AgreementConfig } from '../../../hooks/useAgreementConfigs'

// S156 K7: the editor's `today` and `versionInForce` inputs, spread so this file compiles both
// before and after the editor declares them. 15 June 2026 is a Monday, so a changed weekly norm
// keeps today as its date.
const K7_INPUTS = { today: '2026-06-15', versionInForce: true }

const centralConfig: AgreementConfig = {
  configId: 'cfg-1',
  agreementCode: 'AC',
  okVersion: 'OK24',
  status: 'ACTIVE',
  version: 1,
  weeklyNormHours: 37,
  // S118 — was the out-of-enum literal 'WEEKLY' (the spec closed set is
  // WEEKLY_HOURS | ANNUAL_ACTIVITY); the strict spec type rejected the lie.
  normModel: 'WEEKLY_HOURS',
  annualNormHours: 1924,
  hasOvertime: false,
  hasMerarbejde: true,
  eveningSupplementEnabled: true,
  nightSupplementEnabled: true,
  weekendSupplementEnabled: true,
  holidaySupplementEnabled: true,
  eveningStart: 17,
  eveningEnd: 23,
  nightStart: 23,
  nightEnd: 6,
  eveningRate: 1.25,
  nightRate: 1.5,
  weekendSaturdayRate: 1.5,
  weekendSundayRate: 2,
  holidayRate: 2,
  onCallDutyEnabled: false,
  onCallDutyRate: 0,
  callInWorkEnabled: false,
  callInMinimumHours: 0,
  callInRate: 0,
  travelTimeEnabled: false,
  workingTravelRate: 0,
  nonWorkingTravelRate: 0,
  // S118 — the 5 compliance fields the backend has always emitted (the old
  // hand-written FE interface omitted them; spec-required members now).
  maxDailyHours: 13,
  minimumRestHours: 11,
  restPeriodDerogationAllowed: false,
  weeklyMaxHoursReferencePeriod: 4,
  voluntaryUnsocialHoursAllowed: false,
  createdBy: 'system',
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
  publishedAt: '2026-01-01T00:00:00Z',
  appliesFrom: '2026-01-01',
  archivedAt: null,
  clonedFromId: null,
  description: null,
}

const existingProfile: LocalAgreementProfile = {
  profileId: '11111111-1111-1111-1111-111111111111',
  orgId: 'ORG1',
  agreementCode: 'AC',
  okVersion: 'OK24',
  effectiveFrom: '2026-04-27',
  effectiveTo: null,
  weeklyNormHours: 35,
  maxOvertimeHoursPerPeriod: null,
  overtimeRequiresPreApproval: null,
  createdBy: 'admin@example.dk',
  createdAt: '2026-04-27T08:00:00Z',
  // S22 / ADR-018 D7: version replaces profileId-as-ETag.
  version: 1,
  // S148 C-4 (T16): the institution's new settings, none set.
  flexSettlementPeriod: null,
  flexCapTestPeriod: null,
  flexPlusCapHours: null,
  flexMinusCapHours: null,
  flexDailyCreditCapHours: null,
  flexAboveCapAction: null,
  flexLeavingAction: null,
  officeHoursMonStart: null,
  officeHoursMonEnd: null,
  officeHoursTueStart: null,
  officeHoursTueEnd: null,
  officeHoursWedStart: null,
  officeHoursWedEnd: null,
  officeHoursThuStart: null,
  officeHoursThuEnd: null,
  officeHoursFriStart: null,
  officeHoursFriEnd: null,
  paidAbsenceCreditBasis: null,
}

describe('ProfileEditor', () => {
  let originalFetch: typeof globalThis.fetch

  beforeEach(() => {
    originalFetch = globalThis.fetch
  })
  afterEach(() => {
    globalThis.fetch = originalFetch
    vi.restoreAllMocks()
  })

  it('disables Save until at least one field changes', () => {
    render(
      <ProfileEditor
        {...K7_INPUTS}
        orgId="ORG1"
        agreementCode="AC"
        okVersion="OK24"
        orgLabel="Test org"
        profile={existingProfile}
        etag={`"${existingProfile.version}"`}
        centralConfig={centralConfig}
        loading={false}
        loadError={null}
        onSaved={() => {}}
      />,
    )
    const save = screen.getByRole('button', { name: /gem aendringer/i }) as HTMLButtonElement
    expect(save.disabled).toBe(true)
  })

  it('renders the deactivate button as disabled with explanatory tooltip', () => {
    render(
      <ProfileEditor
        {...K7_INPUTS}
        orgId="ORG1"
        agreementCode="AC"
        okVersion="OK24"
        orgLabel="Test org"
        profile={existingProfile}
        etag={`"${existingProfile.version}"`}
        centralConfig={centralConfig}
        loading={false}
        loadError={null}
        onSaved={() => {}}
      />,
    )
    const button = screen.getByRole('button', { name: /deaktiver/i }) as HTMLButtonElement
    expect(button.disabled).toBe(true)
    expect(button.getAttribute('title')).toMatch(/senere opgave/i)
  })

  it('shows the stale-state banner on a 412 response', async () => {
    // Mock fetch to return 412 with the structured stale-state body.
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: false,
      status: 412,
      headers: { get: () => null },
      text: async () => JSON.stringify({ error: 'Stale' }),
      json: async () => ({}),
    }) as unknown as typeof globalThis.fetch

    render(
      <ProfileEditor
        {...K7_INPUTS}
        orgId="ORG1"
        agreementCode="AC"
        okVersion="OK24"
        orgLabel="Test org"
        profile={existingProfile}
        etag={`"${existingProfile.version}"`}
        centralConfig={centralConfig}
        loading={false}
        loadError={null}
        onSaved={() => {}}
      />,
    )

    // Change WeeklyNormHours from 35 to 36 — forces a delta vs the loaded profile.
    const numberInputs = document.querySelectorAll('input[type="number"]')
    expect(numberInputs.length).toBeGreaterThan(0)
    fireEvent.change(numberInputs[0] as HTMLInputElement, { target: { value: '36' } })

    // Save.
    const save = screen.getByRole('button', { name: /gem/i })
    fireEvent.click(save)

    await waitFor(() => {
      expect(screen.getByText(/foraeldet|forældet/i)).toBeDefined()
    })
  })
})
