// S150 TASK-15099 (OQ-98-1 = (a), R-D106): the agreement code and OK version are the key chosen when a
// configuration is created; the server refuses a save that changes a draft's key (QUAL-294, T98-4), so the
// editor locks both inputs once the configuration exists. Read-only, not disabled: the inputs keep their
// labels and stay in the tab order.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Routes, Route } from 'react-router'
import { AgreementConfigEditor } from '../AgreementConfigEditor'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import { CONFIG_ID, draftConfig } from './agreementConfigFixture'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

beforeEach(() => {
  mockFetch.mockReset()
  mockFetch.mockResolvedValue({
    ok: true,
    status: 200,
    headers: new Headers({ ETag: '"3"' }),
    json: async () => draftConfig,
  })
})

function renderAt(path: string) {
  renderWithCalendar(
    '2026-11-12',
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/global/overenskomster/new" element={<AgreementConfigEditor />} />
        <Route path="/global/overenskomster/:configId" element={<AgreementConfigEditor />} />
      </Routes>
    </MemoryRouter>,
  )
}

describe('AgreementConfigEditor: the key fields', () => {
  // Kind F. Red conditions: on a draft the inputs are editable (readOnly={isReadOnly} is false for a
  // draft), so `readOnly` is false and typing changes the value.
  it('existing draft: the agreement-code and OK-version inputs are read-only, focusable and labelled', async () => {
    renderAt(`/global/overenskomster/${CONFIG_ID}`)
    await screen.findByText('AC / OK24')
    const user = userEvent.setup()

    for (const [label, value] of [['Overenskomstkode', 'AC'], ['OK-version', 'OK24']] as const) {
      const input = screen.getByLabelText(label) as HTMLInputElement
      expect(input.readOnly, `${label} is read-only`).toBe(true)
      expect(input.disabled, `${label} is not disabled`).toBe(false)
      await user.click(input)
      expect(document.activeElement, `${label} takes focus`).toBe(input)
      await user.keyboard('X')
      expect(input.value, `${label} keeps its value`).toBe(value)
    }
  })

  // Kind R: a regression pin; the key is chosen on a new configuration, so it stays editable there.
  it('new configuration: the agreement-code and OK-version inputs are editable', async () => {
    renderAt('/global/overenskomster/new')
    await screen.findByRole('button', { name: 'Tilbage' })
    const user = userEvent.setup()

    for (const label of ['Overenskomstkode', 'OK-version']) {
      const input = screen.getByLabelText(label) as HTMLInputElement
      expect(input.readOnly, `${label} is editable`).toBe(false)
      await user.type(input, 'Z')
      expect(input.value, `${label} takes typing`).toBe('Z')
    }
  })
})
