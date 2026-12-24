// S154 TASK-15410, Step 5a cycle 2 — what a failed save says. The names and sentences are the save
// route's (SkemaEndpoints.cs, EmploymentWindowGate.cs).
import { renderHook, act, waitFor } from '@testing-library/react'
import { useSkema } from '../useSkema'
import { march } from '../../test/skemaMonthFixtures'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const answer = (status: number, body: unknown) => ({
  ok: status < 300,
  status,
  headers: new Headers(),
  json: async () => body,
  text: async () => JSON.stringify(body),
})

async function failedSave(status: number, body: unknown) {
  mockFetch.mockImplementation(async (_url: string, init?: RequestInit) => {
    if (init?.method !== 'POST') return answer(200, march())
    if (status === 0) throw new TypeError('Failed to fetch')
    return answer(status, body)
  })
  const { result } = renderHook(() => useSkema('emp001', 2026, 3))
  await waitFor(() => expect(result.current.data).not.toBeNull())
  await act(async () => {
    await result.current.saveBatch({
      year: 2026, month: 3, entries: [{ date: '2026-03-05', projectCode: 'DRIFT', hours: 1 }], absences: null, workTime: null,
    })
  })
  return result.current.actionError
}

beforeEach(() => mockFetch.mockReset())

// Red conditions (S154 RED): 'outside_employment_period' and 'employment_profile_missing' are told as
// the general refusal. The other rows are GUARDs: a name dropped from the list turns its row red.
describe('a save refused with a named reason says the server\'s Danish sentence', () => {
  it.each([
    [400, 'skema_entry_project_code_missing'],
    [400, 'skema_cell_hours_not_positive'],
    [400, 'skema_cell_hours_over_24'],
    [400, 'skema_cell_cleared_and_posted'],
    [400, 'skema_cell_cleared_twice'],
    [400, 'work_time_interval_unreadable'],
    [400, 'skema_work_time_day_empty'],
    [422, 'work_time_intervals_overlap'],
    [422, 'work_time_exceeds_day'],
    [422, 'absence_type_unknown'],
    [422, 'Entitlement absence on a non-working day'],
    [422, 'employment_profile_missing'],
    [422, 'outside_employment_period'],
  ])('%i %s', async (status, error) => {
    const error_ = await failedSave(status, { error, message: 'Den danske grund.' })

    expect(error_?.message).toBe('Den danske grund.')
  })

  // Their `message` is English, so it is not shown.
  it.each(['skema_cell_date_out_of_range', 'work_time_date_out_of_range'])('400 %s', async (error) => {
    const told = await failedSave(400, { error, message: 'Date is outside the requested period.' })

    expect(told?.message).toBe('serveren afviste ændringerne')
  })
})

// Red conditions (S154 RED): a save that may have been stored is told as not saved.
describe('whether a failed save may have been stored', () => {
  it.each([[0, true], [500, true], [502, true], [503, false], [409, false], [403, false], [400, false]])(
    '%i: unknown is %s',
    async (status, unknown) => {
      const told = await failedSave(status, { error: 'boom' })

      expect(told?.uncertain ?? false).toBe(unknown)
    },
  )
})

// Red conditions (S154 RED): the notice for a save that is not sent again does not say it is unknown.
it('the notice for a dropped save carries that it may have been stored', async () => {
  mockFetch.mockImplementation(async (_url: string, init?: RequestInit) =>
    init?.method === 'POST' ? answer(500, { error: 'boom' }) : answer(200, march()),
  )
  const { result } = renderHook(() => useSkema('emp001', 2026, 3))
  await waitFor(() => expect(result.current.data).not.toBeNull())

  await act(async () => {
    await result.current.saveBatch({
      year: 2026, month: 3, entries: [{ date: '2026-03-05', projectCode: 'DRIFT', hours: 1 }],
      absences: null, workTime: null, isDropped: () => true,
    })
  })

  expect(result.current.droppedSaves).toMatchObject([{ month: 3, uncertain: true }])
})
