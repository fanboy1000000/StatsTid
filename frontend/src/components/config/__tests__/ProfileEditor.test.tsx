// Smoke tests for the profile editor (S21 / TASK-2109).
// Basic functional only — verifies "save disabled until changed" + the
// 412 stale-state banner. Saved-profile behavior + 400 per-field rendering
// are exercised through the change detection / mock fetch.
import { render, screen, fireEvent, waitFor } from '@testing-library/react'
import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'
import { ProfileEditor } from '../ProfileEditor'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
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

// ── S156 TASK-15607 (REF B-16 to B-18, contract K7): the date the editor saves. ──
//
// Tags: [S156 RED] fails before the page task; [S156 GUARD] passes before it, and the comment above it
// names the mutation that turns it red. The profile under test starts on Friday 1 May 2026.
//
// Red conditions: before the change "Gælder fra" starts as the loaded profile's start (empty for a
// first profile) whatever the day or the version, a changed date alone enables the save button, no line
// about the past exists, and a blank switched-on value is sent as null. Each test's comment gives the
// failure text.

const FROM_1_MAY: LocalAgreementProfile = { ...existingProfile, effectiveFrom: '2026-05-01' }
const PAST_1_MAY =
  'Ændringen gælder fra 1. maj 2026, også for måneder der allerede er godkendt eller sendt til løn.'
const PERIOD_CORRECTED = 'Den nuværende periode rettes; der startes ikke en ny.'
const BLANK_REFUSAL = 'Udfyld værdien, eller slå den fra.'
const PLUS_CAP = 'Loft for plussaldo på flex (timer)'

interface EditorInputs {
  profile?: LocalAgreementProfile | null
  today?: string
  versionInForce?: boolean
}

/** The editor with its K7 inputs and a fetch that records what is sent. */
function renderK7({ profile = FROM_1_MAY, today = '2026-06-15', versionInForce = true }: EditorInputs = {}) {
  const puts: Array<Record<string, unknown>> = []
  globalThis.fetch = vi.fn(async (_url: unknown, init?: RequestInit) => {
    if (init?.method === 'PUT') puts.push(JSON.parse(String(init.body)))
    return { ok: true, status: 200, headers: new Headers(), json: async () => ({}), text: async () => '{}' }
  }) as unknown as typeof globalThis.fetch
  const inputs = { today, versionInForce }
  renderWithCalendar(
    today,
    <ProfileEditor
      {...inputs}
      orgId="ORG1"
      agreementCode="AC"
      okVersion="OK24"
      orgLabel="Test org"
      profile={profile}
      etag={profile ? `"${profile.version}"` : null}
      centralConfig={null}
      loading={false}
      loadError={null}
      onSaved={() => {}}
    />,
  )
  return { puts }
}

const dateInput = () => screen.getByLabelText(/G(æ|ae)lder fra/) as HTMLInputElement
const setDate = (value: string) => fireEvent.change(dateInput(), { target: { value } })
const setPlusCap = (value: string) => fireEvent.change(screen.getByLabelText(PLUS_CAP), { target: { value } })
const saveK7 = () =>
  screen.getByRole('button', { name: /^(Gem (æ|ae)ndringer|Opret profil)$/ }) as HTMLButtonElement
const pageText = () => document.body.textContent ?? ''

describe('ProfileEditor — the date it saves (S156)', () => {
  let originalFetch: typeof globalThis.fetch
  beforeEach(() => {
    originalFetch = globalThis.fetch
  })
  afterEach(() => {
    globalThis.fetch = originalFetch
  })

  // Fails: expected '2026-05-01' to be '2026-06-17'.
  it('[S156 RED] B-16: a changed cap with the date untouched is sent with today', async () => {
    const { puts } = renderK7({ today: '2026-06-17' })
    expect(dateInput().value).toBe('2026-06-17')
    setPlusCap('37')
    fireEvent.click(saveK7())
    await waitFor(() => expect(puts).toHaveLength(1))
    expect(puts[0].effectiveFrom).toBe('2026-06-17')
    expect(puts[0].flexPlusCapHours).toBe(37)
  })

  // Fails: expected false to be true.
  it('[S156 RED] B-16: with only the date changed the save button is off', () => {
    renderK7()
    setDate('2026-06-01')
    expect(saveK7().disabled).toBe(true)
  })

  // GUARD (mutation: a date alone turns the button on for a first profile).
  it('[S156 GUARD] a first profile with a date and no value cannot be saved', () => {
    renderK7({ profile: null })
    expect(saveK7().disabled).toBe(true)
  })

  // Fails: expected '' to be '2026-06-15'.
  it('[S156 RED] a first profile starts today and is sent with today once a value is set', async () => {
    const { puts } = renderK7({ profile: null })
    expect(dateInput().value).toBe('2026-06-15')
    setPlusCap('37')
    expect(saveK7().disabled).toBe(false)
    fireEvent.click(saveK7())
    await waitFor(() => expect(puts).toHaveLength(1))
    expect(puts[0].effectiveFrom).toBe('2026-06-15')
  })

  // Fails: expected '2026-05-01' to be ''.
  it('[S156 RED] B-17: a version not in force starts with an empty date, and nothing is sent without one', async () => {
    const { puts } = renderK7({ versionInForce: false })
    expect(dateInput().value).toBe('')
    setPlusCap('37')
    if (!saveK7().disabled) fireEvent.click(saveK7())
    await new Promise(resolve => setTimeout(resolve, 0))
    expect(puts).toHaveLength(0)
  })

  // Fails: expected false to be true (before the change the button is on without a date).
  it('[S156 RED] B-17: a first profile on a version not in force needs a value and a date', () => {
    renderK7({ profile: null, versionInForce: false })
    expect(dateInput().value).toBe('')
    setPlusCap('37')
    expect(saveK7().disabled).toBe(true)
    setDate('2026-03-02')
    expect(saveK7().disabled).toBe(false)
  })

  // A changed weekly norm needs a Monday; 17 June 2026 is a Wednesday and the profile starts on
  // Monday 27 April. Fails: expected '2026-04-27' to be '2026-06-17'.
  it('[S156 RED] a changed weekly norm on a Wednesday empties the date that started as today', async () => {
    const { puts } = renderK7({ profile: existingProfile, today: '2026-06-17' })
    expect(dateInput().value).toBe('2026-06-17')
    fireEvent.change(screen.getByLabelText('Ugentlig normtimer'), { target: { value: '36' } })
    expect(dateInput().value).toBe('')
    fireEvent.click(saveK7())
    await new Promise(resolve => setTimeout(resolve, 0))
    expect(puts).toHaveLength(0)
  })

  // Fails: expected <page text> to contain 'Ændringen gælder fra 1. juni 2026, …'.
  it('[S156 RED] B-17: a date before today says it reaches approved and paid months, and sends it', async () => {
    const { puts } = renderK7()
    setDate('2026-06-01')
    expect(pageText()).toContain(
      'Ændringen gælder fra 1. juni 2026, også for måneder der allerede er godkendt eller sendt til løn.')
    expect(pageText()).not.toContain(PERIOD_CORRECTED)
    setPlusCap('37')
    fireEvent.click(saveK7())
    await waitFor(() => expect(puts).toHaveLength(1))
    expect(puts[0].effectiveFrom).toBe('2026-06-01')
  })

  // Fails: expected <page text> to contain the 1 May sentence.
  it("[S156 RED] B-17: the profile's own start also says the current period is corrected, after the first sentence", () => {
    renderK7()
    setDate('2026-05-01')
    const text = pageText()
    expect(text).toContain(PAST_1_MAY)
    expect(text).toContain(PERIOD_CORRECTED)
    expect(text.indexOf(PAST_1_MAY)).toBeLessThan(text.indexOf(PERIOD_CORRECTED))
  })

  // Fails: expected <page text> to contain the 1 May sentence.
  it('[S156 RED] B-17: a first profile dated back says so and speaks of no current period', () => {
    renderK7({ profile: null })
    setDate('2026-05-01')
    expect(pageText()).toContain(PAST_1_MAY)
    expect(pageText()).not.toContain(PERIOD_CORRECTED)
  })

  // GUARD (mutation: the line shows for today, "<=" instead of "<").
  it('[S156 GUARD] today carries no line about the past', () => {
    renderK7()
    setDate('2026-06-15')
    expect(pageText()).not.toContain('godkendt eller sendt til løn')
  })

  // Fails: Unable to find an element with the text: Udfyld værdien, eller slå den fra.
  it('[S156 RED] B-18: a value emptied but still switched on is refused and not sent', async () => {
    const { puts } = renderK7()
    fireEvent.change(screen.getByLabelText('Ugentlig normtimer'), { target: { value: '' } })
    fireEvent.click(saveK7())
    expect(await screen.findByText(BLANK_REFUSAL)).toBeInTheDocument()
    expect(puts).toHaveLength(0)
  })

  // Fails: Unable to find an element with the text: Udfyld værdien, eller slå den fra.
  it('[S156 RED] B-18: a value switched on and left blank refuses the whole save, other changes included', async () => {
    const { puts } = renderK7()
    fireEvent.click(document.getElementById('override-maxOvertimeHoursPerPeriod-toggle')!)
    setPlusCap('37')
    fireEvent.click(saveK7())
    expect(await screen.findByText(BLANK_REFUSAL)).toBeInTheDocument()
    expect(puts).toHaveLength(0)
  })
})

describe('ProfileEditor — switched on and left blank, nothing else changed (ruling 74 b)', () => {
  let originalFetch: typeof globalThis.fetch
  beforeEach(() => {
    originalFetch = globalThis.fetch
  })
  afterEach(() => {
    globalThis.fetch = originalFetch
  })

  // Fails, both: expected true to be false (the save button is off, so nothing can be said).
  it.each([
    ['a stored profile', FROM_1_MAY],
    ['a first profile', null],
  ])('[S156 RED] on %s the button is on, the press refuses and sends nothing', async (_what, profile) => {
    const { puts } = renderK7({ profile })
    expect(saveK7().disabled).toBe(true)
    fireEvent.click(document.getElementById('override-maxOvertimeHoursPerPeriod-toggle')!)
    expect(saveK7().disabled).toBe(false)
    fireEvent.click(saveK7())
    expect(await screen.findByText(BLANK_REFUSAL)).toBeInTheDocument()
    expect(puts).toHaveLength(0)
  })
})
