// QUAL-302 / PC-5 (S151, TASK-15111) — the header releases its holder of the page lock on every
// path. The count outlives a logout (logout does not reload), so a holder left behind would lock
// the next page that registers.
//
// KIND N (names `lib/pageSaves`). MF-10: `Header` does not release on "saved". Red conditions: the
// first case goes red. `useAuth` is stubbed here on purpose: the header must stay mounted after
// `logout`, which is what lets a leaked holder show.
import { describe, it, expect, vi } from 'vitest'
import { render, screen, fireEvent, waitFor } from '@testing-library/react'
import { Header } from '../Header'
import { isPageLocked, lock, registerPageSaves } from '../../../lib/pageSaves'

const logout = vi.fn()
vi.mock('../../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001' }, role: 'Employee', orgId: 'STY01', logout }),
}))

describe('Header releases its holder of the page lock', () => {
  it('after a completed logout, a page that registers is unlocked', async () => {
    render(<Header />)
    fireEvent.click(screen.getByRole('button', { name: 'Log ud' }))
    await waitFor(() => expect(logout).toHaveBeenCalledTimes(1))
    const unregister = registerPageSaves(async () => 'saved')
    expect(isPageLocked()).toBe(false)
    unregister()
  })

  it('lock() with nothing registered, then a page registers: locked until the release', () => {
    const release = lock()
    const unregister = registerPageSaves(async () => 'saved')
    expect(isPageLocked()).toBe(true)
    release()
    expect(isPageLocked()).toBe(false)
    unregister()
  })

  it('"Bliv på siden" releases the holder', async () => {
    const unregister = registerPageSaves(async () => 'failed')
    render(<Header />)
    fireEvent.click(screen.getByRole('button', { name: 'Log ud' }))
    const dialog = await screen.findByRole('dialog', { name: 'Ikke alt er gemt' })
    expect(isPageLocked()).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Bliv på siden' }))
    expect(isPageLocked()).toBe(false)
    expect(dialog).toBeDefined()
    unregister()
  })

  it('unmounting while the notice is shown releases the holder', async () => {
    const unregister = registerPageSaves(async () => 'refused')
    const { unmount } = render(<Header />)
    fireEvent.click(screen.getByRole('button', { name: 'Log ud' }))
    await screen.findByRole('dialog', { name: 'Ikke alt er gemt' })
    unmount()
    expect(isPageLocked()).toBe(false)
    unregister()
  })
})
