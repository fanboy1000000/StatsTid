// QUAL-302 / PC-5 (S151, TASK-15111) — the header releases its holder of the page lock on every
// path. The count outlives a logout (logout does not reload), so a holder left behind would lock
// the next page that registers.
//
// KIND N (names `lib/pageSaves`). MF-10: `Header` does not release on "saved". Red conditions: the
// first case goes red. `useAuth` is stubbed here on purpose: the header must stay mounted after
// `logout`, which is what lets a leaked holder show.
import { describe, it, expect, vi } from 'vitest'
import { render, screen, fireEvent, waitFor, act } from '@testing-library/react'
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
    await screen.findByRole('dialog', { name: 'Ikke alt er gemt' })
    expect(isPageLocked()).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Bliv på siden' }))
    expect(isPageLocked()).toBe(false)
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Ikke alt er gemt' })).toBeNull())
    expect(logout).not.toHaveBeenCalled()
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

  // Kind N. Mutation: drop the `unmountedRef` branch after the flush (the holder then leaks).
  it('unmounting during the wait releases the holder when the flush answers', async () => {
    let answer!: (o: 'failed') => void
    const unregister = registerPageSaves(() => new Promise((r) => { answer = r }))
    const { unmount } = render(<Header />)
    fireEvent.click(screen.getByRole('button', { name: 'Log ud' }))
    expect(await screen.findByRole('button', { name: 'Logger ud…' })).toBeDisabled()
    expect(isPageLocked()).toBe(true)
    unmount()
    await act(async () => { answer('failed') })
    expect(isPageLocked()).toBe(false)
    unregister()
  })

  // Kind N (the notice's first focus is the safe choice, so a repeated Enter never logs out).
  it('the notice takes its first focus on "Bliv på siden"', async () => {
    const unregister = registerPageSaves(async () => 'failed')
    const { unmount } = render(<Header />)
    fireEvent.click(screen.getByRole('button', { name: 'Log ud' }))
    await screen.findByRole('dialog', { name: 'Ikke alt er gemt' })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Bliv på siden' })).toHaveFocus())
    unmount()
    unregister()
  })
})
