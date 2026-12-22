// AC-19 (the screen): giving past days without a pay code a code, and the answer to an empty pay
// code on all three writes. Server contract: S152 plan C5, `WageTypeMappingEndpoints.cs`.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { WageTypeMappingManagement } from '../WageTypeMappingManagement'

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
vi.stubGlobal('localStorage', {
  getItem: () => 'test-token',
  setItem: () => {},
  removeItem: () => {},
})

const row = {
  timeType: 'NORMAL_WORK', wageType: 'SLS_0110', okVersion: 'OK24',
  agreementCode: 'AC', position: '', description: null, version: 3,
}

function answer(status: number, body: unknown) {
  return {
    ok: status < 300,
    status,
    headers: new Headers(),
    json: async () => body,
    text: async () => JSON.stringify(body),
  }
}

const emptyWageType = answer(422, { error: 'wage_type_missing', message: 'Angiv en lønart.' })

/** Every GET lists one row; every write is answered by `write`. */
function serve(write: () => unknown) {
  mockFetch.mockImplementation(async (_url: string, init?: { method?: string }) =>
    (init?.method ?? 'GET') === 'GET' ? answer(200, [row]) : write())
}

const writes = () =>
  mockFetch.mock.calls.filter(([, init]) => init?.method && init.method !== 'GET')

const field = (label: RegExp) => screen.getByLabelText(label) as HTMLInputElement
const type = (label: RegExp, value: string) => fireEvent.change(field(label), { target: { value } })

async function openFill(firstDay = '2025-03-01', lastDay = '2025-03-31', wageType = 'SLS_0200') {
  const user = userEvent.setup()
  render(<WageTypeMappingManagement />)
  await screen.findByText('SLS_0110')
  await user.click(screen.getByRole('button', { name: 'Udfyld manglende lønart' }))
  type(/^Tidstype/, 'PARENTAL_LEAVE')
  type(/^Lønart/, wageType)
  type(/^OK Version/, 'OK24')
  type(/^Aftale/, 'AC')
  type(/^Stilling/, 'RESEARCHER')
  type(/^Første dag/, firstDay)
  type(/^Sidste dag/, lastDay)
  return user
}

async function fillAndConfirm(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('button', { name: 'Videre' }))
  await user.click(screen.getByRole('button', { name: 'Bekræft og gem' }))
}

beforeEach(() => {
  mockFetch.mockReset()
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date('2025-06-16T10:00:00Z'))
})
afterEach(() => {
  vi.useRealTimers()
})

describe('filling a missing pay code', () => {
  it('writes nothing before the confirmation, then sends the days with the end exclusive', async () => {
    serve(() => answer(201, { ...row, version: 1, effectiveFrom: '2025-03-01', effectiveTo: '2025-04-01' }))
    const user = await openFill()
    await user.click(screen.getByRole('button', { name: 'Videre' }))

    expect(within(screen.getByRole('dialog')).getByText(
      'Lønart SLS_0200 gemmes for PARENTAL_LEAVE (AC, OK24, stilling RESEARCHER) fra og med 01-03-2025 til og med 31-03-2025. En udfyldning kan ikke rettes bagud.',
    )).toBeDefined()
    expect(writes()).toHaveLength(0)

    await user.click(screen.getByRole('button', { name: 'Bekræft og gem' }))
    await screen.findByText(/Udfyldningen er gemt/)
    expect(writes()).toHaveLength(1)
    const [url, init] = writes()[0]
    expect(url).toBe('/api/admin/wage-type-mappings/gap-fills')
    expect(init.method).toBe('POST')
    expect(JSON.parse(init.body)).toEqual({
      timeType: 'PARENTAL_LEAVE', wageType: 'SLS_0200', okVersion: 'OK24', agreementCode: 'AC',
      position: 'RESEARCHER', description: null, effectiveFrom: '2025-03-01', effectiveTo: '2025-04-01',
    })
    expect(screen.queryByLabelText(/^Første dag/)).toBeNull()
  })

  it('leaves the end open when no last day is given', async () => {
    serve(() => answer(201, { ...row, version: 1, effectiveFrom: '2025-03-01', effectiveTo: null }))
    const user = await openFill('2025-03-01', '')
    await user.click(screen.getByRole('button', { name: 'Videre' }))
    expect(within(screen.getByRole('dialog')).getByText(/fra og med 01-03-2025 og uden slutdato\./)).toBeDefined()
    await user.click(screen.getByRole('button', { name: 'Bekræft og gem' }))
    await screen.findByText(/Udfyldningen er gemt/)
    expect(JSON.parse(writes()[0][1].body).effectiveTo).toBeNull()
  })

  it('locks the fields while the request is out', async () => {
    serve(() => new Promise(() => {}))
    const user = await openFill()
    await fillAndConfirm(user)
    expect(field(/^Lønart/).matches(':disabled')).toBe(true)
    expect(field(/^Første dag/).matches(':disabled')).toBe(true)
  })

  it.each([
    [
      'wrong dates',
      422,
      { error: 'gap_fill_dates_invalid', today: '2025-06-16', message: 'x' },
      'Datoerne er forkerte. Første dag skal ligge før i dag. Sidste dag må ikke ligge før første dag og skal ligge før i dag.',
    ],
    [
      'a covered day',
      409,
      { error: 'gap_fill_day_covered', coveredDate: '2025-03-14', message: 'x' },
      'Der er allerede en lønart den 14-03-2025. Kun dage uden lønart kan udfyldes. Intet er gemt.',
    ],
  ])('says in Danish why %s is refused and keeps what was typed', async (_name, status, body, sentence) => {
    serve(() => answer(status, body))
    const user = await openFill()
    await fillAndConfirm(user)
    await screen.findByText(sentence)
    expect(field(/^Lønart/).value).toBe('SLS_0200')
    expect(field(/^Første dag/).value).toBe('2025-03-01')
    expect(field(/^Lønart/).matches(':disabled')).toBe(false)
  })

  it('offers the ordinary create, filled in, when the gap starts today', async () => {
    serve(() => answer(201, row))
    const user = await openFill('2025-06-16', '')
    expect(screen.queryByRole('button', { name: 'Videre' })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Opret almindelig tilknytning' }))
    expect(screen.getByRole('heading', { name: 'Opret lonartstilknytning' })).toBeDefined()
    expect(field(/^Tidstype/).value).toBe('PARENTAL_LEAVE')
    expect(field(/^Lonart/).value).toBe('SLS_0200')
    expect(field(/^Stilling/).value).toBe('RESEARCHER')
    expect(writes()).toHaveLength(0)
  })
})

describe('an empty pay code', () => {
  function expectAtField(input: HTMLInputElement) {
    expect(input.getAttribute('aria-invalid')).toBe('true')
    const id = input.getAttribute('aria-describedby') ?? ''
    expect(document.getElementById(id)?.textContent).toBe('Skriv en lønart.')
  }

  it.each(['', '  '])('fill: shows the sentence at the field and keeps the rest (typed %j)', async (typed) => {
    serve(() => emptyWageType)
    const user = await openFill('2025-03-01', '2025-03-31', typed)
    await fillAndConfirm(user)
    await screen.findByText('Skriv en lønart.')
    expectAtField(field(/^Lønart/))
    expect(field(/^Lønart/).value).toBe(typed)
    expect(field(/^Tidstype/).value).toBe('PARENTAL_LEAVE')
  })

  it.each(['', '  '])('create: shows the sentence at the field and keeps the rest (typed %j)', async (typed) => {
    serve(() => emptyWageType)
    const user = userEvent.setup()
    render(<WageTypeMappingManagement />)
    await screen.findByText('SLS_0110')
    await user.click(screen.getByRole('button', { name: 'Opret ny' }))
    type(/^Tidstype/, 'VACATION')
    type(/^Lonart/, typed)
    type(/^OK Version/, 'OK24')
    type(/^Aftale/, 'AC')
    await user.click(screen.getByRole('button', { name: 'Opret' }))
    await screen.findByText('Skriv en lønart.')
    expectAtField(field(/^Lonart/))
    expect(field(/^Lonart/).value).toBe(typed)
    expect(field(/^Tidstype/).value).toBe('VACATION')
  })

  it('create: locks the fields while the request is out', async () => {
    serve(() => new Promise(() => {}))
    const user = userEvent.setup()
    render(<WageTypeMappingManagement />)
    await screen.findByText('SLS_0110')
    await user.click(screen.getByRole('button', { name: 'Opret ny' }))
    type(/^Tidstype/, 'VACATION')
    type(/^Lonart/, 'SLS_1')
    type(/^OK Version/, 'OK24')
    type(/^Aftale/, 'AC')
    await user.click(screen.getByRole('button', { name: 'Opret' }))
    expect(field(/^Lonart/).matches(':disabled')).toBe(true)
  })

  it('change: shows the sentence at the field, keeps what was typed, and clears it on cancel', async () => {
    serve(() => emptyWageType)
    const user = userEvent.setup()
    render(<WageTypeMappingManagement />)
    await screen.findByText('SLS_0110')
    await user.click(screen.getByRole('button', { name: 'Rediger' }))
    type(/^Lønart for NORMAL_WORK/, '  ')
    await user.click(screen.getByRole('button', { name: 'Gem' }))
    await screen.findByText('Skriv en lønart.')
    expectAtField(field(/^Lønart for NORMAL_WORK/))
    expect(field(/^Lønart for NORMAL_WORK/).value).toBe('  ')

    const table = screen.getByRole('table')
    await user.click(within(table).getByRole('button', { name: 'Annuller' }))
    await waitFor(() => expect(screen.queryByText('Skriv en lønart.')).toBeNull())
  })
})
