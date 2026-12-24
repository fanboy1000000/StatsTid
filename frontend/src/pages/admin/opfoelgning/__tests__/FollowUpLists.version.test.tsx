// TASK-15243 (AC-29, AC-41; QUAL-309) - the leaver's final month is approved and rejected at the
// version the row holds: from the list, or from the send's answer. Real client, stubbed fetch.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, fireEvent, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router'
import { renderWithCalendar } from '../../../../test/renderWithCalendar'
import { LeaverFinalMonthList } from '../FollowUpLists'
import { OpfoelgningPage } from '../OpfoelgningPage'
import type { HrFollowUpMonthItem, HrLeaverFinalMonthResponse } from '../../../../hooks/useHrFollowUp'

vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'hr1', role: 'LocalHR' }, role: 'LocalHR', orgId: 'org1', isAuthenticated: true, login: vi.fn(), logout: vi.fn() }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
const storage: Record<string, string> = { statstid_token: 'test-token' }
vi.stubGlobal('localStorage', {
  getItem: (k: string) => storage[k] ?? null,
  setItem: (k: string, v: string) => { storage[k] = v },
  removeItem: (k: string) => { delete storage[k] },
})

const PID = '11111111-1111-1111-1111-111111111111'
const T = 'list-leaver-final-month'
const id = (what: string) => `${T}-${what}-mette-2026-3`

function item(over: Partial<HrFollowUpMonthItem> = {}): HrFollowUpMonthItem {
  return {
    employeeId: 'mette', displayName: 'Mette Leaver', orgId: 'org1', year: 2026, month: 3,
    periodStatus: 'EMPLOYEE_APPROVED', periodId: PID, periodVersion: 3, ageAnchor: '2026-04-10',
    daysPastAnchor: 4, deadlineSource: 'stored', lastManagerDay: '2026-03-18', firstHrOnlyDay: '2026-03-19', ...over,
  }
}
function response(body: unknown, status = 200) {
  return { ok: status >= 200 && status < 300, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) }
}
let posts: { url: string; ifMatch: string | undefined }[]
let answer: (url: string) => unknown
let gets: string[]
let list: HrFollowUpMonthItem[]

beforeEach(() => {
  posts = []
  gets = []
  list = [item()]
  answer = () => response({ periodId: PID, status: 'APPROVED', version: 4 })
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') {
      posts.push({ url, ifMatch: (init.headers as Record<string, string>)['If-Match'] })
      return answer(url)
    }
    gets.push(url)
    if (url.includes('/api/skema/')) return response({ error: 'month_changing', message: 'Måneden er ved at blive ændret. Prøv igen.' }, 409)
    if (url.includes('leaver-final-month')) return response({ today: '2026-04-14', lookbackFloor: '2025-04-14', count: list.length, items: list })
    return response({ today: '2026-04-14', lookbackFloor: '2025-04-14', count: 0, items: [], employeeLate: [], approverLate: [] })
  })
})

function renderList(items: HrFollowUpMonthItem[], onStale: () => void = () => {}) {
  const data = { today: '2026-04-14', lookbackFloor: '2025-04-14', count: items.length, items } as unknown as HrLeaverFinalMonthResponse
  renderWithCalendar('2026-04-14',
    <MemoryRouter><LeaverFinalMonthList data={data} loading={false} error={null} onResolved={() => {}} onStale={onStale} /></MemoryRouter>)
}

/** Writes a reason in the row's reject box and confirms: a rejection needs one (S155, K2). */
function confirmReject() {
  fireEvent.change(screen.getByLabelText('Begrundelse for afvisning af Mette Leaver'), { target: { value: 'Mangler dage' } })
  fireEvent.click(screen.getByTestId(id('reject-confirm')))
}

describe('leaver rows send the version (AC-29)', () => {
  // RED: no If-Match header.
  it('approve', async () => {
    renderList([item()])
    fireEvent.click(screen.getByTestId(id('approve')))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0]).toEqual({ url: `/api/approval/${PID}/approve`, ifMatch: '"3"' })
  })

  it('reject', async () => {
    renderList([item()])
    fireEvent.click(screen.getByTestId(id('reject')))
    confirmReject()
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0]).toEqual({ url: `/api/approval/${PID}/reject`, ifMatch: '"3"' })
  })

  it('right after HR sent the month, the version of the send answer', async () => {
    answer = (url) => url.endsWith('/send')
      ? response({ periodId: PID, status: 'EMPLOYEE_APPROVED', version: 2 })
      : response({ periodId: PID, status: 'APPROVED', version: 3 })
    renderList([item({ periodStatus: 'NONE', periodId: null, periodVersion: null })])
    fireEvent.click(screen.getByTestId(id('send')))
    fireEvent.click(await screen.findByTestId(id('approve')))
    await waitFor(() => expect(posts).toHaveLength(2))
    expect(posts[0].ifMatch).toBeUndefined()
    expect(posts[1].ifMatch).toBe('"2"')
  })

  it('without a version nothing can be pressed', () => {
    renderList([item({ periodVersion: null })])
    expect(screen.getByTestId(id('approve'))).toBeDisabled()
    expect(screen.getByTestId(id('reject'))).toBeDisabled()
  })

  // RED: the 412 is worded "Handlingen mislykkedes" and the list is not reloaded.
  it.each([['approve', 'godkendt'], ['reject', 'afvist']])('412 on %s says the month changed and asks for the list again', async (act, word) => {
    answer = () => response({ error: 'Concurrency precondition failed', expectedVersion: 3, actualVersion: 5, currentState: 'EMPLOYEE_APPROVED' }, 412)
    const onStale = vi.fn()
    renderList([item()], onStale)
    fireEvent.click(screen.getByTestId(id(act)))
    if (act === 'reject') confirmReject()
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent(`Måneden er ændret, siden du åbnede den. Den er ikke ${word}.`)
    expect(onStale).toHaveBeenCalledTimes(1)
    expect(posts).toHaveLength(1)
  })

  // RED: a 428 reads "Handlingen mislykkedes" and nothing is fetched; a 500 the same.
  it.each([
    [428, 'listen skal hentes igen'],
    [500, 'det er uvist, om måneden blev godkendt'],
  ])('a %i is explained and the list is fetched again', async (status, text) => {
    answer = () => response({ error: 'x' }, status)
    const onStale = vi.fn()
    renderList([item()], onStale)
    fireEvent.click(screen.getByTestId(id('approve')))
    expect(await screen.findByRole('alert')).toHaveTextContent(text)
    expect(onStale).toHaveBeenCalledTimes(1)
  })

  it('a 500 on reject is unknown', async () => {
    answer = () => response({ error: 'x' }, 500)
    const onStale = vi.fn()
    renderList([item()], onStale)
    fireEvent.click(screen.getByTestId(id('reject')))
    confirmReject()
    expect(await screen.findByRole('alert')).toHaveTextContent('det er uvist, om måneden blev afvist')
    expect(onStale).toHaveBeenCalledTimes(1)
  })

  it('no answer is called unknown', async () => {
    answer = () => Promise.reject(new TypeError('Failed to fetch'))
    renderList([item()])
    fireEvent.click(screen.getByTestId(id('approve')))
    expect(await screen.findByRole('alert')).toHaveTextContent('uvist')
  })

  it('month_changing on the opened month: the server sentence and "Prøv igen"', async () => {
    renderList([item()])
    fireEvent.click(screen.getByTestId(id('open')))
    expect(await screen.findByText('Måneden er ved at blive ændret. Prøv igen.')).toBeInTheDocument()
    const before = gets.length
    fireEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(gets.length).toBeGreaterThan(before))
    // The retry meets the same answer, and says so again.
    expect(await screen.findByText('Måneden er ved at blive ændret. Prøv igen.')).toBeInTheDocument()
  })

  // RED: the open list keeps the old version after a 412.
  it('on the page, a 412 reloads the open list and keeps the message', async () => {
    answer = () => {
      list = [item({ periodVersion: 5 })]
      return response({ error: 'Concurrency precondition failed' }, 412)
    }
    renderWithCalendar('2026-04-14',
      <MemoryRouter initialEntries={['/admin/opfoelgning/leaver-final-month']}>
        <Routes><Route path="/admin/opfoelgning/:tile" element={<OpfoelgningPage />} /></Routes>
      </MemoryRouter>)
    fireEvent.click(await screen.findByTestId(id('approve')))
    await screen.findByText(/Måneden er ændret, siden du åbnede den/)
    answer = () => response({ periodId: PID, status: 'APPROVED', version: 6 })
    await waitFor(() => expect(screen.getByTestId(id('approve'))).toBeEnabled())
    fireEvent.click(screen.getByTestId(id('approve')))
    await waitFor(() => expect(posts).toHaveLength(2))
    expect(posts[1].ifMatch).toBe('"5"')
  })
})

describe('a leaver month is rejected only with a reason (S155, B-7, K2)', () => {
  const box = () => screen.getByLabelText('Begrundelse for afvisning af Mette Leaver')
  const confirm = () => screen.getByTestId(id('reject-confirm'))

  // S155 RED. Red conditions: today the confirm button is enabled with no text, so the first
  // `toBeDisabled` fails with "Received element is not disabled"; the placeholder reads
  // "Begrundelse (valgfri)" and there is no maxlength. M26 is caught by the spaces step.
  it('the confirm button is off until the trimmed reason has a character; "valgfri" is gone; 1000 characters at most', async () => {
    renderList([item()])
    fireEvent.click(screen.getByTestId(id('reject')))
    expect(confirm()).toBeDisabled()
    expect(box()).toHaveAttribute('placeholder', 'Begrundelse')
    expect(screen.getByTestId(`${T}-row-mette-2026-3`)).not.toHaveTextContent(/valgfri/i)
    expect(box()).toHaveAttribute('maxlength', '1000')
    // Step-5a ruling 22: the field says why the button is off.
    expect(box()).toBeRequired()
    expect(box()).toHaveAccessibleDescription('En begrundelse er påkrævet.')
    expect(screen.getByText('En begrundelse er påkrævet.')).toBeVisible()

    fireEvent.change(box(), { target: { value: '  \n  ' } })
    expect(confirm()).toBeDisabled()
    fireEvent.click(confirm())
    fireEvent.change(box(), { target: { value: 'x' } })
    expect(confirm()).toBeEnabled()
    fireEvent.change(box(), { target: { value: '' } })
    expect(confirm()).toBeDisabled()
    expect(posts).toHaveLength(0)
  })
})

describe('the reason box while a rejection is out (ruling 86 a)', () => {
  it('[S156 RED] is off, and on again with the reason kept after a refusal', async () => {
    let release = () => {}
    const gate = new Promise<void>((resolve) => { release = resolve })
    answer = async () => { await gate; return response({ error: 'x' }, 409) }
    renderList([item()])
    fireEvent.click(screen.getByTestId(id('reject')))
    confirmReject()
    const reason = screen.getByLabelText('Begrundelse for afvisning af Mette Leaver') as HTMLTextAreaElement
    expect(reason).toBeDisabled()
    release()
    await waitFor(() => expect(reason).toBeEnabled())
    expect(reason.value).toBe('Mangler dage')
  })
})
