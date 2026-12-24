// The person drawer as HR meets it: the whole "Organisation & medarbejdere" page on the fake
// server (S156, K6). Nothing here knows how the drawer and its host talk to each other.
// Each test file that uses it mocks `AuthContext` itself (`vi.mock` is per file).

import { expect } from 'vitest'
import { screen, fireEvent, waitFor, within, render } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { ToastProvider } from '../../../../components/ui/Toast'
import { CalendarTestProvider } from '../../../../test/renderWithCalendar'
import { OrganisationOgMedarbejdere } from '../../OrganisationOgMedarbejdere'
import { VEJL } from './personServer'

export const TODAY = '2026-07-16'

export function renderPage(today = TODAY) {
  const tree = (day: string) => (
    <CalendarTestProvider today={day}>
      <MemoryRouter>
        <ToastProvider>
          <OrganisationOgMedarbejdere />
        </ToastProvider>
      </MemoryRouter>
    </CalendarTestProvider>
  )
  const view = render(tree(today))
  return { setToday: (day: string) => view.rerender(tree(day)) }
}

/** The drawer is the first dialog; a picker or a confirm step lies above it. */
export const drawer = () => screen.getAllByRole('dialog')[0]
export const field = (testId: string) => screen.getByTestId(testId) as HTMLInputElement
export const type = (testId: string, value: string) => fireEvent.change(field(testId), { target: { value } })
export const press = (testId: string) => fireEvent.click(screen.getByTestId(testId))
export const page = () => document.body.textContent ?? ''
export const sees = (text: string | RegExp) =>
  waitFor(() =>
    typeof text === 'string' ? expect(page()).toContain(text) : expect(page()).toMatch(text),
  )

export const saveButton = () =>
  within(drawer()).getByRole('button', { name: /^(Gem ændringer|Gemmer\.\.\.|Opret medarbejder)$/ })
export const save = () => fireEvent.click(saveButton())
export const closeDrawer = () => fireEvent.click(within(drawer()).getAllByRole('button', { name: 'Luk' })[0])

export async function selectUnit(unitId = VEJL) {
  fireEvent.click(await screen.findByTestId(`tree-row-${unitId}`))
}

/** Wait until the drawer shows this person and can be typed in. */
export async function loaded(name: string) {
  await waitFor(() => {
    expect(screen.queryByTestId('person-drawer-loading')).toBeNull()
    expect(field('ep-display-name').value).toBe(name)
    expect(field('ep-display-name')).toBeEnabled()
  })
}

export async function clickPerson(id: string) {
  fireEvent.click(await screen.findByTestId(`person-edit-${id}`))
}

export async function openPerson(id = 'anna', name = 'Anna Andersen') {
  await selectUnit()
  await clickPerson(id)
  await loaded(name)
}

export async function openCreate() {
  await selectUnit()
  fireEvent.click(await screen.findByTestId('person-action-create'))
  await screen.findByTestId('pd-create-user-id')
}

export function fillCreate() {
  type('pd-create-user-id', 'ny')
  type('pd-create-username', 'ny')
  type('pd-create-password', 'pw')
  type('ep-display-name', 'Ny Person')
}

/** The drawer's lock after a half-saved save: nothing to type in, no save, "Hent" and "Luk" work. */
export async function expectLocked() {
  const reload = await screen.findByRole('button', { name: 'Hent medarbejderen igen' })
  expect(reload).toBeEnabled()
  expect(field('ep-display-name')).toBeDisabled()
  expect(field('ep-email')).toBeDisabled()
  expect(field('pd-placement')).toBeDisabled()
  expect(saveButton()).toBeDisabled()
  expect(within(drawer()).getAllByRole('button', { name: 'Luk' })[0]).toBeEnabled()
}

export const reload = () => fireEvent.click(screen.getByRole('button', { name: 'Hent medarbejderen igen' }))

/** Lets answers that were just released reach the screen. */
export const settle = () => new Promise((resolve) => setTimeout(resolve, 80))
