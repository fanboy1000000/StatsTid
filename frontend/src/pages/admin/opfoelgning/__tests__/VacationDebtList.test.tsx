// TASK-15706 D: HR's list, tile and form for vacation days owed ("Skyldige feriedage"), and the
// review row's "Skylder n dage". Expected texts are REFINEMENT-15706-r3 "Texts on screen".
// Every mocked answer is one the server contract (PLAN-15706) can give.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router'
import { OpfoelgningPage } from '../OpfoelgningPage'
import { SettlementReviewsList } from '../FollowUpLists'

vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: 'LocalHR', user: { employeeId: 'hr1', role: 'LocalHR' } }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
const mockStorage: Record<string, string> = { statstid_token: 'test-token' }
vi.stubGlobal('localStorage', {
  getItem: (k: string) => mockStorage[k] ?? null,
  setItem: (k: string, v: string) => { mockStorage[k] = v },
  removeItem: (k: string) => { delete mockStorage[k] },
})

function response(status: number, body: unknown) {
  return {
    ok: status < 300,
    status,
    headers: new Headers(),
    json: async () => body,
    text: async () => JSON.stringify(body),
  }
}

type Item = Record<string, unknown> & { employeeId: string }

function item(over: Partial<Item> = {}): Item {
  return {
    employeeId: 'mette', employeeName: 'Mette Hansen', entitlementYear: 2025, state: 'WAITING',
    daysOwed: 3.01, earned: 21.99, broughtIn: 0, taken: 25, daysMovedOn: 0, daysPaidOut: 0,
    ageDays: 116, hasLeft: false, corrections: [{ kind: 'HIRE_DATE', on: '2026-10-12' }], decision: null,
    ...over,
  }
}
const decision = (over: Record<string, unknown> = {}) => ({
  cause: 'ERROR_OR_CORRECTION', outcome: 'CLAIMED', reason: 'Fejl i ansættelsesdatoen', daysOwed: 3.01, version: 4, ...over,
})

const WAITING = item()
const CHANGED = item({
  employeeId: 'jonas', employeeName: 'Jonas Holm', state: 'CHANGED', daysOwed: 0, earned: 25, taken: 25,
  ageDays: 200, decision: decision(),
})
const CLAIMED = item({
  employeeId: 'ali', employeeName: 'Ali Aziz', state: 'CLAIMED', daysOwed: 4.6, earned: 10.4, taken: 15,
  ageDays: 500, decision: decision({ cause: 'AGREED_ADVANCE', daysOwed: 4.6, version: 1 }),
})

/** Empty answers for the eleven other reads. */
function otherRead(path: string): unknown {
  if (path.endsWith('/backdate-worklist')) return []
  if (path.endsWith('/transfer-agreements-needed')) {
    return { items: [], count: 0, windowOpen: true, windowOpensOn: '2025-11-01', deadline: '2025-12-31', daysToDeadline: 6, cannotCompute: [], cannotComputeCount: 0, projectionNote: '' }
  }
  return { items: [], count: 0, orphans: [], expiredDelegations: [], today: '2026-12-25', lookbackFloor: '2025-12-25' }
}

interface Server {
  items: Item[]
  cannotCompute?: unknown[]
  /** The PUT's answer; `after` is what the list answers from then on. */
  put?: { status: number; body: unknown; after?: Item[] } | 'offline'
}

function serve(server: Server) {
  let items = server.items
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const path = url.split('?')[0]
    if (init?.method === 'PUT') {
      const put = server.put
      if (!put) throw new Error(`Unexpected PUT ${url}`)
      if (put === 'offline') throw new TypeError('Failed to fetch')
      if (put.after) items = put.after
      return response(put.status, put.body)
    }
    if (path.endsWith('/api/hr/follow-up/vacation-debts')) {
      return response(200, { items, cannotCompute: server.cannotCompute ?? [] })
    }
    return response(200, otherRead(path))
  })
}

function renderPage(tile = '/vacation-debts') {
  return render(
    <MemoryRouter initialEntries={[`/admin/opfoelgning${tile}`]}>
      <Routes>
        <Route path="/admin/opfoelgning" element={<OpfoelgningPage />} />
        <Route path="/admin/opfoelgning/:tile" element={<OpfoelgningPage />} />
      </Routes>
    </MemoryRouter>,
  )
}

const row = (id: string, year = 2025) => screen.findByTestId(`list-vacation-debts-row-${id}-${year}`)
const block = async (id: string) => (await row(id)).parentElement as HTMLElement
const puts = () => mockFetch.mock.calls.filter(([, init]) => (init as RequestInit | undefined)?.method === 'PUT')
const sent = (n = 0) => {
  const [url, init] = puts()[n] as [string, RequestInit]
  return { url, headers: init.headers as Record<string, string>, body: JSON.parse(init.body as string) }
}

type User = ReturnType<typeof userEvent.setup>
async function open(user: User, name: string) {
  await user.click(await screen.findByRole('button', { name: new RegExp(`^(Afgør|Ret), ${name}`) }))
  return screen.getByRole('form', { name: new RegExp(name) })
}
async function fill(user: User, outcome = 'Eftergiv kravet', cause = 'En fejl eller en senere rettelse') {
  await user.click(screen.getByRole('radio', { name: cause }))
  await user.click(screen.getByRole('radio', { name: outcome }))
  await user.type(screen.getByRole('textbox'), 'Begrundet')
}
const save = (user: User) => user.click(screen.getByRole('button', { name: 'Gem' }))
const CLAIM = 'Kræv løn tilbage for dagene. HR klarer kravet uden for StatsTid'
const AGREED = 'Ferie på forskud, som var aftalt'
const REASON_LABEL = 'Begrundelse. Skriv ikke om helbred eller andre private forhold.'
const WARNING = 'Det er tvivlsomt, om I kan kræve betaling for ferie, der var aftalt på forskud. Få det vurderet, før I rejser kravet.'
const saved = { cause: 'ERROR_OR_CORRECTION', outcome: 'GIVEN_UP', reason: 'Begrundet', daysOwed: 3.01, version: 1 }

beforeEach(() => {
  mockFetch.mockReset()
})

describe('the tile (criterion 24)', () => {
  it('counts waiting and changed cases, and the list shows all three', async () => {
    serve({ items: [WAITING, CHANGED, CLAIMED] })
    renderPage()
    await waitFor(() => expect(screen.getByTestId('tile-vacation-debts-count')).toHaveTextContent('2'))
    expect(screen.getByTestId('tile-vacation-debts')).toHaveTextContent('Skyldige feriedage')
    // The oldest counted case, not the older decided one.
    expect(screen.getByTestId('tile-vacation-debts-oldest')).toHaveTextContent('200 dage')
    expect(screen.getByTestId('tile-vacation-debts-tile').dataset.coloured).toBe('false')
    const rows = await screen.findAllByTestId(/^list-vacation-debts-row-/)
    expect(rows.map((r) => r.dataset.testid)).toEqual([
      'list-vacation-debts-row-mette-2025', 'list-vacation-debts-row-jonas-2025', 'list-vacation-debts-row-ali-2025',
    ])
  })

  it('criterion 27: also says how many years could not be worked out', async () => {
    serve({ items: [], cannotCompute: [{ employeeId: 'bo', employeeName: 'Bo Berg', entitlementYear: 2025, missing: 'PROFILE' }] })
    renderPage('')
    await waitFor(() => expect(screen.getByTestId('tile-vacation-debts-footnote')).toHaveTextContent('1 kunne ikke beregnes'))
    expect(screen.getByTestId('tile-vacation-debts-count')).toHaveTextContent('0')
  })

  it('has no such line when every year was worked out', async () => {
    serve({ items: [WAITING] })
    renderPage('')
    await waitFor(() => expect(screen.getByTestId('tile-vacation-debts-count')).toHaveTextContent('1'))
    expect(screen.queryByTestId('tile-vacation-debts-footnote')).toBeNull()
  })

  it('says it could not be read instead of 0', async () => {
    serve({ items: [] })
    const base = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) =>
      url.endsWith('/vacation-debts') ? response(500, {}) : base(url, init))
    renderPage('')
    await waitFor(() => expect(screen.getByTestId('tile-vacation-debts')).toHaveTextContent('Kunne ikke hentes'))
  })
})

describe('the list', () => {
  it('has the heading, the two notes, the columns and a waiting row', async () => {
    serve({ items: [WAITING] })
    renderPage()
    const list = await screen.findByTestId('list-vacation-debts')
    const line = await row('mette')
    expect(within(list).getByRole('heading', { name: 'Skyldige feriedage' })).toBeInTheDocument()
    expect(list).toHaveTextContent('Medarbejdere, der har holdt flere feriedage, end de optjente og fik overført i et afsluttet ferieår. StatsTid flytter ikke dagene og trækker ikke i løn.')
    expect(list).toHaveTextContent('Afgør sagen hurtigt: Venter I, kan kravet gå tabt. Betales lønnen først tilbage i et senere kalenderår, end den blev udbetalt, skal kravet opgøres før skat.')
    expect(within(list).getAllByRole('columnheader').map((h) => h.textContent)).toEqual([
      'Medarbejder', 'Ferieår', 'Skylder', 'Optjent, overført og holdt', 'Seneste rettelse', 'Ferieåret sluttede', 'Status',
    ])
    expect(within(line).getAllByRole('cell').slice(0, 6).map((c) => c.textContent)).toEqual([
      'Mette Hansen', '2025/26', '3,01 dage', '21,99 / 0 / 25', '12-10-2026: Ansættelsesdatoen blev rettet.', '31-08-2026 (116 dage siden)',
    ])
    expect(line).toHaveTextContent('Venter på afgørelse')
  })

  it('criterion 25: each correction is named, newest first, and none is said in words', async () => {
    serve({ items: [
      item({ corrections: [{ kind: 'DAYS_RECALCULATED', on: '2026-11-03' }, { kind: 'HIRE_DATE', on: '2026-10-12' }, { kind: 'SOMETHING_NEW', on: '2026-10-01' }] }),
      item({ employeeId: 'bo', employeeName: 'Bo Berg', corrections: [] }),
    ] })
    renderPage()
    const lines = within(await row('mette')).getAllByRole('cell')[4].children
    expect([...lines].map((l) => l.textContent)).toEqual([
      '03-11-2026: De holdte dage blev genberegnet.', '12-10-2026: Ansættelsesdatoen blev rettet.', '01-10-2026',
    ])
    expect(await row('bo')).toHaveTextContent('StatsTid kan ikke se, hvad der har ændret tallet.')
  })

  it('says that nobody owes days only when nothing is missing', async () => {
    serve({ items: [] })
    renderPage()
    expect(await screen.findByTestId('list-vacation-debts-empty')).toHaveTextContent('Ingen skylder feriedage fra et tidligere ferieår.')
  })

  it('criterion 20: names the person, the year and what is missing', async () => {
    const missing = (employeeName: string, m: string) => ({ employeeId: employeeName, employeeName, entitlementYear: 2025, missing: m })
    serve({ items: [], cannotCompute: [
      missing('Jonas Holm', 'AGREEMENT'), missing('Bo Berg', 'PROFILE'), missing('Carl Dam', 'VACATION_RULES'), missing('Dora Elm', 'OTHER'),
    ] })
    renderPage()
    const list = await screen.findByTestId('list-vacation-debts')
    await within(list).findByText(/Jonas Holm/)
    expect(within(list).getAllByRole('listitem').map((l) => l.textContent)).toEqual([
      'Jonas Holm, 2025/26: Der mangler en overenskomst for perioden. HR skal rette oplysningen, før dagene kan beregnes.',
      'Bo Berg, 2025/26: Der mangler stillingsoplysninger for perioden. HR skal rette oplysningen, før dagene kan beregnes.',
      'Carl Dam, 2025/26: Der mangler ferieregler for overenskomsten, som en administrator skal rette.',
      'Dora Elm, 2025/26: Dagene kunne ikke beregnes. Kontakt en administrator.',
    ])
    expect(screen.queryByTestId('list-vacation-debts-empty')).toBeNull()
  })

  it('criterion 3: says which days the settlement moved or paid out', async () => {
    serve({ items: [item({ daysOwed: 0.01, daysMovedOn: 3 }), item({ employeeId: 'bo', employeeName: 'Bo Berg', daysPaidOut: 3 })] })
    renderPage()
    expect(await block('mette')).toHaveTextContent('Ved opgørelsen blev 3 dage overført til næste ferieår. Det er ikke med i tallet. Se listen over rettelser.')
    expect(screen.getByTestId('list-vacation-debts')).toHaveTextContent('Ved opgørelsen blev 3 dage udbetalt. Det er ikke med i tallet. Se listen over rettelser.')
  })

  it.each([
    [1, '1 dag'],
    [1.01, '1,01 dage'],
  ])('%s days owed reads "%s"', async (daysOwed, words) => {
    serve({ items: [item({ daysOwed, daysMovedOn: daysOwed })] })
    renderPage()
    expect(within(await row('mette')).getAllByRole('cell')[2].textContent).toBe(words)
    expect(await block('mette')).toHaveTextContent(`Ved opgørelsen blev ${words} overført til næste ferieår.`)
  })

  it('a refused save says "skylder nu 1 dag" for one day', async () => {
    serve({ items: [WAITING], put: { status: 409, body: { code: 'NUMBERS_CHANGED', daysOwed: 1 }, after: [item({ daysOwed: 1, earned: 24 })] } })
    const user = userEvent.setup()
    renderPage()
    await open(user, 'Mette Hansen')
    await fill(user)
    await save(user)
    expect(await screen.findByRole('alert')).toHaveTextContent('Medarbejderen skylder nu 1 dag. Se sagen igen.')
  })

  it.each([
    ['CLAIMED', 'CLAIMED', 'Løn kræves tilbage'],
    ['GIVEN_UP', 'GIVEN_UP', 'Eftergivet'],
    ['WITHDRAWN', 'WITHDRAWN', 'Kravet er trukket tilbage'],
  ])('a %s case says so, with the reason', async (state, outcome, text) => {
    serve({ items: [item({ state, daysOwed: state === 'WITHDRAWN' ? 0 : 3.01, decision: decision({ outcome, daysOwed: state === 'WITHDRAWN' ? 0 : 3.01 }) })] })
    renderPage()
    const line = await row('mette')
    expect(line).toHaveTextContent(text)
    expect(line).toHaveTextContent('Begrundelse: Fejl i ansættelsesdatoen')
    // A withdrawn claim at 0 has nothing left to decide.
    expect(within(line).queryByRole('button') !== null).toBe(state !== 'WITHDRAWN')
  })

  it('criteria 5 and 9: a changed case says what changed, days or only the numbers', async () => {
    serve({ items: [CHANGED, item({ state: 'CHANGED', earned: 25, taken: 28.01, decision: decision({ outcome: 'GIVEN_UP' }) })] })
    renderPage()
    expect(await row('jonas')).toHaveTextContent('Afgørelsen passer ikke længere: 3,01 dage dengang, 0 nu.')
    expect(await row('mette')).toHaveTextContent('Skylder stadig 3,01 dage, men tallene bag er ændret')
  })

  it('a new debt after a withdrawn claim says so', async () => {
    serve({ items: [item({ state: 'CHANGED', daysOwed: 2.12, earned: 22.88, decision: decision({ outcome: 'WITHDRAWN', daysOwed: 0 }) })] })
    renderPage()
    expect(await row('mette')).toHaveTextContent('Kravet blev trukket tilbage. Medarbejderen skylder nu 2,12 dage.')
    expect(await row('mette')).not.toHaveTextContent('dengang')
  })

  it('criterion 18: one\'s own case has no form and no reason; a leaver is marked', async () => {
    serve({ items: [
      item({ employeeId: 'hr1', employeeName: 'Hanne HR', state: 'CLAIMED', decision: decision({ reason: null }) }),
      item({ hasLeft: true }),
    ] })
    renderPage()
    const own = await block('hr1')
    const list = screen.getByTestId('list-vacation-debts')
    expect(list).toHaveTextContent('Din egen sag skal afgøres af en anden i HR.')
    expect(within(own).queryByRole('button', { name: /Hanne HR/ })).toBeNull()
    expect(await row('hr1')).not.toHaveTextContent('Begrundelse')
    expect(list).toHaveTextContent('Medarbejderen er fratrådt og kan ikke se sagen i StatsTid.')
  })

  it('shows nothing for a state it does not know', async () => {
    serve({ items: [item({ state: 'SOMETHING_NEW' })] })
    renderPage()
    const line = await row('mette')
    expect(within(line).getAllByRole('cell')[6].textContent).toBe('')
  })
})

describe('the form', () => {
  it('criterion 17: agreed and claimed warns, and can still be saved', async () => {
    const ali = item({ employeeId: 'ali', employeeName: 'Ali Aziz', daysOwed: 4.6, earned: 10.4, taken: 15 })
    serve({ items: [ali], put: { status: 200, body: { ...saved, cause: 'AGREED_ADVANCE', outcome: 'CLAIMED' } } })
    const user = userEvent.setup()
    renderPage()
    const form = await open(user, 'Ali Aziz')
    expect(within(form).getByRole('group', { name: 'Hvorfor skylder medarbejderen dage?' })).toBeInTheDocument()
    expect(within(form).getByRole('group', { name: 'Hvad er besluttet?' })).toBeInTheDocument()
    expect(within(form).queryByRole('radio', { name: 'Træk kravet tilbage' })).toBeNull()
    expect(form).not.toHaveTextContent(WARNING)
    await user.click(screen.getByRole('radio', { name: AGREED }))
    await user.click(screen.getByRole('radio', { name: CLAIM }))
    expect(within(form).getByRole('status')).toHaveTextContent(WARNING)
    expect(screen.getByRole('button', { name: 'Gem' })).toBeDisabled()
    await user.type(screen.getByRole('textbox', { name: REASON_LABEL }), 'Aftalt med lederen')
    await save(user)
    await waitFor(() => expect(puts()).toHaveLength(1))
    expect(sent().body).toEqual({ cause: 'AGREED_ADVANCE', outcome: 'CLAIMED', reason: 'Aftalt med lederen', earned: 10.4, broughtIn: 0, taken: 15 })
  })

  it('helps with a mistake, and requires a reason', async () => {
    serve({ items: [WAITING] })
    const user = userEvent.setup()
    renderPage()
    const form = await open(user, 'Mette Hansen')
    await user.click(screen.getByRole('radio', { name: 'En fejl eller en senere rettelse' }))
    expect(form).toHaveTextContent('Som hovedregel skal medarbejderen kun betale tilbage, hvis vedkommende burde have indset fejlen.')
    await user.click(screen.getByRole('radio', { name: 'Eftergiv kravet' }))
    await user.type(screen.getByRole('textbox'), '   ')
    expect(screen.getByRole('textbox')).toBeRequired()
    expect(screen.getByRole('button', { name: 'Gem' })).toBeDisabled()
  })

  it('a first decision is sent with If-None-Match; list, tile and focus follow', async () => {
    const after = item({ state: 'GIVEN_UP', decision: saved })
    serve({ items: [WAITING], put: { status: 200, body: saved, after: [after] } })
    const user = userEvent.setup()
    renderPage()
    await open(user, 'Mette Hansen')
    await fill(user)
    await save(user)
    await waitFor(() => expect(screen.getByTestId('tile-vacation-debts-count')).toHaveTextContent('0'))
    expect(await row('mette')).toHaveTextContent('Eftergivet')
    expect(screen.queryByRole('form')).toBeNull()
    await waitFor(() => expect(screen.getByTestId('list-vacation-debts-status-mette-2025')).toHaveFocus())
    expect(sent().url).toBe('/api/vacation-debts/mette/2025/decision')
    expect(sent().headers['If-None-Match']).toBe('*')
    expect(sent().headers['If-Match']).toBeUndefined()
    // The settlement review list shows the decision, so it is read again too.
    expect(mockFetch.mock.calls.filter(([u]) => String(u).endsWith('/settlement-reviews'))).toHaveLength(2)
  })

  it('criterion 10: at 0 only the withdrawal, sent with the stored cause and If-Match', async () => {
    serve({ items: [CHANGED], put: { status: 200, body: { ...saved, outcome: 'WITHDRAWN', daysOwed: 0, version: 5 }, after: [] } })
    const user = userEvent.setup()
    renderPage()
    const form = await open(user, 'Jonas Holm')
    expect(within(form).getAllByRole('radio')).toHaveLength(1)
    await user.click(screen.getByRole('radio', { name: 'Træk kravet tilbage' }))
    await user.type(screen.getByRole('textbox'), 'Rettelsen var forkert')
    await save(user)
    // The row is gone: the focus goes to the list's heading.
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Skyldige feriedage' })).toHaveFocus())
    expect(sent().headers['If-Match']).toBe('"4"')
    expect(sent().body).toMatchObject({ cause: 'ERROR_OR_CORRECTION', outcome: 'WITHDRAWN', earned: 25, taken: 25 })
  })

  const refusals: [string, NonNullable<Server['put']>, string][] = [
    ['changed numbers', { status: 409, body: { code: 'NUMBERS_CHANGED', daysOwed: 2.12 }, after: [item({ daysOwed: 2.12, earned: 22.88 })] },
      'Tallene er ændret. Medarbejderen skylder nu 2,12 dage. Se sagen igen. Intet er gemt.'],
    ['someone first', { status: 412, body: {}, after: [item({ state: 'CLAIMED', decision: decision({ version: 7 }) })] },
      'En anden har ændret sagen. Den er hentet igen. Intet er gemt.'],
    ['a waived settlement', { status: 409, body: { code: 'SETTLEMENT_WAIVED' } },
      'Kravet er allerede eftergivet i afregningen af fratrædelsen. Intet er gemt.'],
    ['another organisation', { status: 409, body: { error: 'x' } },
      'Medarbejderen er flyttet til en anden organisation, mens du gemte. Intet er gemt.'],
    ['another refusal', { status: 422, body: { error: 'x' } }, 'Handlingen mislykkedes. Prøv igen.'],
    ['a server fault', { status: 500, body: {} }, 'Serveren svarede med en fejl – det er uvist, om afgørelsen blev gemt.'],
    ['no answer', 'offline', 'Intet svar fra serveren – det er uvist, om afgørelsen blev gemt.'],
  ]
  it.each(refusals)('%s: says so, keeps what was written and moves the focus there', async (_name, put, text) => {
    serve({ items: [WAITING], put })
    const user = userEvent.setup()
    renderPage()
    await open(user, 'Mette Hansen')
    await fill(user)
    await save(user)
    const alert = await screen.findByRole('alert')
    expect(alert.textContent).toBe(text)
    // Read again after every refusal; the form is still there with what was written.
    await waitFor(() => expect(mockFetch.mock.calls.filter(([u]) => String(u).endsWith('/vacation-debts'))).toHaveLength(2))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Gem' })).toBeEnabled())
    expect(screen.getByRole('textbox')).toHaveValue('Begrundet')
    expect(screen.getByRole('radio', { name: 'Eftergiv kravet' })).toBeChecked()
    expect(screen.getByRole('alert').parentElement).toHaveFocus()
  })

  it('the next save after a refusal sends the numbers and the version now shown', async () => {
    const now = item({ daysOwed: 2.12, earned: 22.88, state: 'CHANGED', decision: decision({ version: 7 }) })
    serve({ items: [WAITING], put: { status: 412, body: {}, after: [now] } })
    const user = userEvent.setup()
    renderPage()
    await open(user, 'Mette Hansen')
    await fill(user)
    await save(user)
    await waitFor(() => expect(screen.getByTestId('list-vacation-debts-row-mette-2025')).toHaveTextContent('2,12 dage'))
    await save(user)
    await waitFor(() => expect(puts()).toHaveLength(2))
    expect(sent(1).headers['If-Match']).toBe('"7"')
    expect(sent(1).body.earned).toBe(22.88)
  })

  it('when the case is gone after a refusal, the message and the written reason stay', async () => {
    serve({ items: [WAITING], put: { status: 409, body: { code: 'NUMBERS_CHANGED', daysOwed: 0 }, after: [] } })
    const user = userEvent.setup()
    renderPage()
    await open(user, 'Mette Hansen')
    await fill(user)
    await save(user)
    await waitFor(() => expect(screen.queryByTestId('list-vacation-debts-row-mette-2025')).toBeNull())
    expect(screen.getByRole('alert')).toHaveTextContent('Intet er gemt.')
    expect(screen.getByRole('textbox')).toHaveValue('Begrundet')
    expect(screen.getByRole('textbox')).toHaveAttribute('readonly')
  })
})

describe('the review list (criteria 22 and 23)', () => {
  const review = (over: Record<string, unknown>) => ({
    employeeId: 'jonas', entitlementType: 'VACATION', entitlementYear: 2026, settlementSequence: 1, source: 'row' as const,
    settlementState: 'PENDING_REVIEW' as const, trigger: 'TERMINATION' as const, reviewDisposition: null, flaggedDays: 2,
    version: 1, ageAnchor: '2027-01-31T00:00:00Z', ageDays: 3, primaryOrgId: 'org1', debtDecisionOutcome: null, ...over,
  })
  const cellFor = (over: Record<string, unknown>) => {
    render(
      <MemoryRouter>
        <SettlementReviewsList
          data={{ items: [review(over)], count: 1, today: '2027-02-03', eventSourceLagNote: '' }}
          loading={false} error={null}
        />
      </MemoryRouter>,
    )
    return within(screen.getByTestId('list-settlement-reviews-row-jonas-2026')).getAllByRole('cell')[4]
  }

  it('says "Skylder 2 dage" for a debt in the leaving year', () => {
    expect(cellFor({}).textContent).toBe('Skylder 2 dage')
  })

  it('keeps the bare number for days left in an earlier year', () => {
    expect(cellFor({ trigger: 'YEAR_END', flaggedDays: 5 }).textContent).toBe('5')
  })

  it.each([
    ['CLAIMED', 'løn kræves tilbage'],
    ['GIVEN_UP', 'eftergivet'],
    ['WITHDRAWN', 'kravet er trukket tilbage'],
  ])('shows the decision %s', (debtDecisionOutcome, words) => {
    expect(cellFor({ debtDecisionOutcome })).toHaveTextContent(`Afgjort under Skyldige feriedage: ${words}.`)
  })
})
