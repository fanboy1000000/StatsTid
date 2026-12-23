// AC-19 (the screen): giving past days without a pay code a code, and the answer to an empty pay
// code on all three writes; what a refused change or delete says; the page's Danish text. Server contract: S152 plan C5, `WageTypeMappingEndpoints.cs`.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { WageTypeMappingManagement } from '../WageTypeMappingManagement'
import { renderWithCalendar } from '../../../test/renderWithCalendar'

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

/** The server's day. The device's clock is faked to another one, so reading it shows. */
const TODAY = '2025-06-16'
const renderPage = () => renderWithCalendar(TODAY, <WageTypeMappingManagement />)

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
  renderPage()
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
  vi.setSystemTime(new Date('2025-07-01T10:00:00Z'))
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
    expect(screen.getByRole('heading', { name: 'Opret lønartstilknytning' })).toBeDefined()
    expect(field(/^Tidstype/).value).toBe('PARENTAL_LEAVE')
    expect(field(/^Lønart/).value).toBe('SLS_0200')
    expect(field(/^Stilling/).value).toBe('RESEARCHER')
    expect(writes()).toHaveLength(0)
    await waitFor(() => expect(document.activeElement).toBe(field(/^Tidstype/)))
  })

  it('moves the focus to the success message', async () => {
    serve(() => answer(201, row))
    const user = await openFill()
    await fillAndConfirm(user)
    const message = await screen.findByText(/Udfyldningen er gemt/)
    await waitFor(() => expect(document.activeElement?.contains(message)).toBe(true))
    expect(document.activeElement).not.toBe(document.body)
  })

  it.each([
    ['2024-12-31', '2025-01-01'],
    ['2024-02-28', '2024-02-29'],
    ['2024-02-29', '2024-03-01'],
  ])('sends the day after %s as the end', async (lastDay, end) => {
    serve(() => answer(201, row))
    const user = await openFill('2024-01-01', lastDay)
    await fillAndConfirm(user)
    await screen.findByText(/Udfyldningen er gemt/)
    expect(JSON.parse(writes()[0][1].body).effectiveTo).toBe(end)
  })

  it('sends one request however often "Bekræft og gem" is clicked', async () => {
    serve(() => new Promise(() => {}))
    const user = await openFill()
    await user.click(screen.getByRole('button', { name: 'Videre' }))
    const confirm = screen.getByRole('button', { name: 'Bekræft og gem' })
    await user.click(confirm)
    await user.click(confirm)
    expect(writes()).toHaveLength(1)
  })

  it('says under the last day, in visible text, when to leave it empty', async () => {
    serve(() => answer(201, row))
    await openFill()
    const hint = screen.getByText('Lad feltet stå tomt, hvis hullet går til og med i dag.')
    expect(field(/^Sidste dag/).getAttribute('aria-describedby')).toBe(hint.id)
  })

  it('says that an unrecognised refusal was not saved, without a cause', async () => {
    serve(() => answer(409, { error: 'boom' }))
    const user = await openFill()
    await fillAndConfirm(user)
    await screen.findByText('Udfyldningen blev ikke gemt. Prøv igen.')
    expect(document.body.textContent).not.toContain('{"')
  })
})

describe('a refused create', () => {
  async function createRefused(status: number, body: unknown) {
    serve(() => answer(status, body))
    const user = userEvent.setup()
    renderPage()
    await screen.findByText('SLS_0110')
    await user.click(screen.getByRole('button', { name: 'Opret ny' }))
    type(/^Tidstype/, 'VACATION')
    type(/^Lønart/, 'SLS_1')
    type(/^OK Version/, 'OK24')
    type(/^Aftale/, 'AC')
    await user.click(screen.getByRole('button', { name: 'Opret' }))
  }

  it.each([
    [412, { error: 'Concurrency precondition failed', message: 'x' }, 'Der findes allerede en tilknytning for denne kombination.'],
    [400, { error: 'boom' }, 'Tilknytningen blev ikke oprettet. Prøv igen.'],
  ])('answered %i: says so in the form, in Danish', async (status, body, sentence) => {
    await createRefused(status, body)
    await screen.findByText(sentence)
    expect(screen.queryByTestId('stale-conflict-banner')).toBeNull()
    expect(field(/^Lønart/).value).toBe('SLS_1')
    expect(document.body.textContent).not.toContain('{"')
  })
})

describe('stray spaces', () => {
  function typeSpaced() {
    type(/^Tidstype/, ' VACATION ')
    type(/^Lønart/, ' SLS_1 ')
    type(/^OK Version/, ' OK24 ')
    type(/^Aftale/, ' AC ')
    type(/^Stilling/, '  ')
  }
  const trimmed = { timeType: 'VACATION', wageType: 'SLS_1', okVersion: 'OK24', agreementCode: 'AC', position: '' }

  it('are left out of the fill sentence and body, and stay in the fields', async () => {
    serve(() => new Promise(() => {}))
    const user = await openFill()
    typeSpaced()
    await user.click(screen.getByRole('button', { name: 'Videre' }))
    expect(within(screen.getByRole('dialog')).getByText(/^Lønart /).textContent)
      .toContain('Lønart SLS_1 gemmes for VACATION (AC, OK24, generel)')
    await user.click(screen.getByRole('button', { name: 'Bekræft og gem' }))
    expect(JSON.parse(writes()[0][1].body)).toMatchObject(trimmed)
    expect(field(/^Lønart/).value).toBe(' SLS_1 ')
  })

  it('are left out of the create body', async () => {
    serve(() => new Promise(() => {}))
    const user = userEvent.setup()
    renderPage()
    await screen.findByText('SLS_0110')
    await user.click(screen.getByRole('button', { name: 'Opret ny' }))
    typeSpaced()
    await user.click(screen.getByRole('button', { name: 'Opret' }))
    expect(JSON.parse(writes()[0][1].body)).toMatchObject(trimmed)
    expect(field(/^Lønart/).value).toBe(' SLS_1 ')
  })

  it('are left out of the changed code', async () => {
    serve(() => new Promise(() => {}))
    const user = userEvent.setup()
    renderPage()
    await screen.findByText('SLS_0110')
    await user.click(screen.getByRole('button', { name: 'Rediger' }))
    type(/^Lønart for NORMAL_WORK/, ' SLS_9 ')
    await user.click(screen.getByRole('button', { name: 'Gem' }))
    expect(JSON.parse(writes()[0][1].body).wageType).toBe('SLS_9')
    expect(field(/^Lønart for NORMAL_WORK/).value).toBe(' SLS_9 ')
  })
})

describe('an empty pay code', () => {
  function expectAtField(input: HTMLInputElement) {
    expect(input.getAttribute('aria-invalid')).toBe('true')
    const id = input.getAttribute('aria-describedby') ?? ''
    expect(document.getElementById(id)?.textContent).toBe('Skriv en lønart.')
  }

  it.each(['', '  '])('fill: is caught at "Videre", with no dialog (typed %j)', async (typed) => {
    serve(() => emptyWageType)
    const user = await openFill('2025-03-01', '2025-03-31', typed)
    await user.click(screen.getByRole('button', { name: 'Videre' }))
    expect(screen.queryByRole('dialog')).toBeNull()
    expectAtField(field(/^Lønart/))
    expect(field(/^Lønart/).value).toBe(typed)
    expect(field(/^Tidstype/).value).toBe('PARENTAL_LEAVE')
    expect(field(/^Lønart/).getAttribute('aria-required')).toBe('true')
    await waitFor(() => expect(document.activeElement).toBe(field(/^Lønart/)))
    expect(writes()).toHaveLength(0)
  })

  it("fill: the server's answer lands at the field, which gets the focus", async () => {
    serve(() => emptyWageType)
    const user = await openFill()
    await fillAndConfirm(user)
    await screen.findByText('Skriv en lønart.')
    expectAtField(field(/^Lønart/))
    await waitFor(() => expect(document.activeElement).toBe(field(/^Lønart/)))
  })

  it.each(['', '  '])('create: shows the sentence at the field and keeps the rest (typed %j)', async (typed) => {
    serve(() => emptyWageType)
    const user = userEvent.setup()
    renderPage()
    await screen.findByText('SLS_0110')
    await user.click(screen.getByRole('button', { name: 'Opret ny' }))
    type(/^Tidstype/, 'VACATION')
    type(/^Lønart/, typed)
    type(/^OK Version/, 'OK24')
    type(/^Aftale/, 'AC')
    await user.click(screen.getByRole('button', { name: 'Opret' }))
    await screen.findByText('Skriv en lønart.')
    expectAtField(field(/^Lønart/))
    expect(field(/^Lønart/).value).toBe(typed)
    expect(field(/^Tidstype/).value).toBe('VACATION')
    await waitFor(() => expect(document.activeElement).toBe(field(/^Lønart/)))
  })

  it('create: locks the fields while the request is out', async () => {
    serve(() => new Promise(() => {}))
    const user = userEvent.setup()
    renderPage()
    await screen.findByText('SLS_0110')
    await user.click(screen.getByRole('button', { name: 'Opret ny' }))
    type(/^Tidstype/, 'VACATION')
    type(/^Lønart/, 'SLS_1')
    type(/^OK Version/, 'OK24')
    type(/^Aftale/, 'AC')
    await user.click(screen.getByRole('button', { name: 'Opret' }))
    expect(field(/^Lønart/).matches(':disabled')).toBe(true)
  })

  it('change: shows the sentence at the field, keeps what was typed, and clears it on cancel', async () => {
    serve(() => emptyWageType)
    const user = userEvent.setup()
    renderPage()
    await screen.findByText('SLS_0110')
    await user.click(screen.getByRole('button', { name: 'Rediger' }))
    type(/^Lønart for NORMAL_WORK/, '  ')
    await user.click(screen.getByRole('button', { name: 'Gem' }))
    await screen.findByText('Skriv en lønart.')
    expectAtField(field(/^Lønart for NORMAL_WORK/))
    expect(field(/^Lønart for NORMAL_WORK/).getAttribute('aria-required')).toBe('true')
    await waitFor(() => expect(document.activeElement).toBe(field(/^Lønart for NORMAL_WORK/)))
    expect(field(/^Lønart for NORMAL_WORK/).value).toBe('  ')

    const table = screen.getByRole('table')
    await user.click(within(table).getByRole('button', { name: 'Annuller' }))
    await waitFor(() => expect(screen.queryByText('Skriv en lønart.')).toBeNull())
  })
})

describe('a refused change or delete, with the create form closed', () => {
  const rowOf = () => screen.getByText('NORMAL_WORK').closest('tr') as HTMLTableRowElement

  async function open(write: () => unknown) {
    serve(write)
    const user = userEvent.setup()
    renderPage()
    await screen.findByText('SLS_0110')
    return user
  }

  async function change(write: () => unknown) {
    const user = await open(write)
    await user.click(screen.getByRole('button', { name: 'Rediger' }))
    type(/^Lønart for NORMAL_WORK/, 'SLS_0999')
    await user.click(screen.getByRole('button', { name: 'Gem' }))
    return user
  }

  async function remove(write: () => unknown) {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    const user = await open(write)
    await user.click(screen.getByRole('button', { name: 'Slet' }))
    return user
  }

  it.each([
    [400, { error: 'boom' }, 'Ændringen blev ikke gemt. Prøv igen.'],
    [404, { error: 'Wage type mapping not found' }, 'Ændringen blev ikke gemt. Tilknytningen findes ikke længere.'],
    [412, { expectedVersion: 3, actualVersion: 4 }, 'Ændringen blev ikke gemt. Tilknytningen er ændret i mellemtiden.'],
  ])('change answered %i: says so in the row and keeps what was typed', async (status, body, sentence) => {
    await change(() => answer(status, body))
    await waitFor(() => expect(within(rowOf()).getByText(sentence)).toBeDefined())
    expect(field(/^Lønart for NORMAL_WORK/).value).toBe('SLS_0999')
    expect(document.body.textContent).not.toContain('{"')
  })

  it.each([
    [400, { error: 'boom' }, 'Tilknytningen blev ikke slettet. Prøv igen.'],
    [404, { error: 'Wage type mapping not found' }, 'Tilknytningen blev ikke slettet. Den findes ikke længere.'],
    [412, { expectedVersion: 3, actualVersion: 4 }, 'Tilknytningen blev ikke slettet. Den er ændret i mellemtiden.'],
  ])('delete answered %i: says so in the row', async (status, body, sentence) => {
    await remove(() => answer(status, body))
    await waitFor(() => expect(within(rowOf()).getByText(sentence)).toBeDefined())
    expect(document.body.textContent).not.toContain('{"')
  })

  it('drops the sentence when the change is cancelled', async () => {
    const user = await change(() => answer(400, {}))
    await screen.findByText('Ændringen blev ikke gemt. Prøv igen.')
    await user.click(within(rowOf()).getByRole('button', { name: 'Annuller' }))
    expect(screen.queryByText('Ændringen blev ikke gemt. Prøv igen.')).toBeNull()
  })

  it('writes the page in Danish letters, the stale banner included', async () => {
    await change(() => answer(412, { expectedVersion: 3, actualVersion: 4 }))
    const banner = await screen.findByTestId('stale-conflict-banner')
    expect(banner.textContent).toContain('Din handling var baseret på en forældet tilstand.')
    expect(within(banner).getByRole('button', { name: 'Genindlæs' })).toBeDefined()
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Lønartstilknytninger')
    expect(screen.getByRole('columnheader', { name: 'Lønart' })).toBeDefined()
  })

  it('writes the empty list and the create form in Danish letters', async () => {
    mockFetch.mockImplementation(async () => answer(200, []))
    const user = userEvent.setup()
    renderPage()
    await screen.findByText('Ingen lønartstilknytninger fundet')
    await user.click(screen.getByRole('button', { name: 'Opret ny' }))
    await user.type(field(/^Tidstype/), ' ')
    fireEvent.submit(field(/^Tidstype/).closest('form') as HTMLFormElement)
    expect(screen.getByRole('heading', { name: 'Opret lønartstilknytning' })).toBeDefined()
    expect(field(/^Lønart/)).toBeDefined()
    expect(screen.getByText('Udfyld venligst alle påkrævede felter.')).toBeDefined()
  })
})
