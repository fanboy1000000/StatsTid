// The separate quota page shows a refused number in Danish (AC-14).
import { describe, it, expect, vi } from 'vitest'
import { render, screen, fireEvent } from '@testing-library/react'
import { EntitlementConfigEditor } from '../EntitlementConfigEditor'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

describe('AC-14: the separate quota page', () => {
  it('shows the Danish sentence, not the server body', async () => {
    mockFetch.mockImplementation(async (_url: string, init?: RequestInit) => {
      const refused = init?.method === 'POST'
      const body = refused ? { error: 'VACATION reset_month must be 9 (x).', suppliedResetMonth: 1 } : []
      return {
        ok: !refused,
        status: refused ? 422 : 200,
        headers: new Headers(),
        json: async () => body,
        text: async () => JSON.stringify(body),
      }
    })
    render(<EntitlementConfigEditor />)
    fireEvent.click(screen.getByRole('button', { name: 'Opret ny' }))
    const set = (id: string, value: string) =>
      fireEvent.change(document.getElementById(id) as HTMLElement, { target: { value } })
    set('ec-agreement', 'AC')
    set('ec-okversion', 'OK24')
    fireEvent.click(screen.getByRole('button', { name: 'Opret' }))

    expect(await screen.findByText(
      'Ferie skal nulstilles i september (ferieåret går fra 1. september til 31. august).',
    )).toBeInTheDocument()
    expect(screen.queryByText(/reset_month/)).toBeNull()
  })
})
