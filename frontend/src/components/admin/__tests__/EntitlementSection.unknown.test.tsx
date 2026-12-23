// S152 ruling 101 — a quota write with no answer or a server fault may be stored: the section says
// that it is unknown, reads the quotas again and keeps the typed text.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { render, screen, fireEvent } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { EntitlementSection, type Entitlement } from '../EntitlementSection'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const row: Entitlement = {
  configId: 'e-1', entitlementType: 'CARE_DAY', agreementCode: 'AC', okVersion: 'OK24', annualQuota: 2,
  accrualModel: 'IMMEDIATE', resetMonth: 1, carryoverMax: 1, proRateByPartTime: false,
  isPerEpisode: false, minAge: null, description: null, fullDayOnly: true,
  effectiveFrom: '2026-04-01', effectiveTo: null, version: 4,
}

const section = (rows: Entitlement[], onRefresh: () => Promise<boolean>) => (
  <MemoryRouter>
    <EntitlementSection configId="cfg-1" entitlements={rows} readOnly={false} onRefresh={onRefresh} />
  </MemoryRouter>
)
const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))
const set = (label: RegExp, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } })
const value = (label: RegExp) => (screen.getByLabelText(label) as HTMLInputElement).value
const noClaimOfRefusal = () => expect(document.body.textContent).not.toMatch(/afvist|ikke gemt|boom/)

beforeEach(() => { mockFetch.mockReset() })
afterEach(() => { vi.restoreAllMocks() })

describe.each([[0, 'Intet svar fra serveren'], [500, 'Serveren svarede med en fejl']])(
  'an unknown answer to a quota write (status %i)', (status, lead) => {
    const sentence = (what: string) => `${lead} – det er uvist, om ${what}. Kvoterne er hentet igen.`
    const answer = () => mockFetch.mockImplementation(async () => {
      if (status === 0) throw new TypeError('Failed to fetch')
      return { ok: false, status, headers: new Headers(), json: async () => ({ error: 'boom' }), text: async () => '{"error":"boom"}' }
    })

    it('create: keeps the dialog and its text', async () => {
      answer()
      const onRefresh = vi.fn(async () => true)
      const { rerender } = render(section([], onRefresh))
      click('Tilfoej berettigelse')
      set(/^Aarlig kvote/, '7')
      click('Opret')
      expect((await screen.findAllByText(sentence('kvoten blev oprettet'))).length).toBeGreaterThan(0)
      expect(onRefresh).toHaveBeenCalledTimes(1)
      expect(value(/^Aarlig kvote/)).toBe('7')
      // The quotas read again hold the new one: the dialog still names the type it was opened for.
      rerender(section([{ ...row, entitlementType: 'VACATION' }], onRefresh))
      expect(value(/^Type/)).toBe('VACATION')
      noClaimOfRefusal()
    })

    it('change: keeps the dialog and its text', async () => {
      answer()
      const onRefresh = vi.fn(async () => true)
      render(section([row], onRefresh))
      click('Rediger')
      set(/^Aarlig kvote/, '9')
      click('Gem')
      expect((await screen.findAllByText(sentence('kvoten blev gemt'))).length).toBeGreaterThan(0)
      expect(onRefresh).toHaveBeenCalledTimes(1)
      expect(value(/^Aarlig kvote/)).toBe('9')
      noClaimOfRefusal()
    })

    it('delete: reads the quotas again', async () => {
      answer()
      vi.spyOn(window, 'confirm').mockReturnValue(true)
      const onRefresh = vi.fn(async () => true)
      render(section([row], onRefresh))
      click('Slet')
      expect(await screen.findByText(sentence('kvoten blev slettet'))).toBeInTheDocument()
      expect(onRefresh).toHaveBeenCalledTimes(1)
      noClaimOfRefusal()
    })

    it('offers another try when the quotas cannot be read', async () => {
      answer()
      vi.spyOn(window, 'confirm').mockReturnValue(true)
      const onRefresh = vi.fn(async () => false)
      render(section([row], onRefresh))
      click('Slet')
      await screen.findByText(`${lead} – det er uvist, om kvoten blev slettet. Kvoterne kunne ikke hentes igen.`)
      onRefresh.mockResolvedValue(true)
      click('Prøv igen')
      expect(await screen.findByText(sentence('kvoten blev slettet'))).toBeInTheDocument()
    })
  })
