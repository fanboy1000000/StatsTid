// S154 TASK-15408-T — the audit page when the audit read is refused (plan PLAN-s154 contract K3; REF C2;
// criterion C-9, page half). The server answers 400 with `{ error }`, a Danish sentence, for a date it
// cannot use. The page shows that sentence; an answer it cannot read gets a Danish sentence of its own.
//
// The mock returns what `apiClient` really returns on a refusal: the raw response text in `error`
// (or "HTTP <status>" for an empty body, or the fetch error's text with status 0).
//
// Red conditions (S154 RED, on the base): the page prints `error` as it stands, so the sentence test
// finds no element whose text is exactly the sentence (the alert reads `{"error":"..."}`), and each
// unreadable case finds the raw text on screen.
// GUARD (S154 GUARD): passes on the base; the mutation is named beside each.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { StrictMode } from 'react'
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { AuditLogView } from '../AuditLogView'

const api = vi.hoisted(() => ({ get: vi.fn() }))
vi.mock('../../../lib/api', () => ({ apiClient: { get: api.get } }))

/** The server's three sentences (K3). */
const UNREADABLE_DATE = 'Datoen kan ikke læses. Den skal skrives som åååå-mm-dd, for eksempel 2026-12-31.'
const OUTSIDE_RANGE = 'Datoen skal ligge fra 2000-01-01 til 2100-12-31.'
const FROM_AFTER_TO = 'Fra-datoen må ikke ligge efter til-datoen.'

const refusal = (status: number, error: string) => ({ ok: false, status, error })
const badRequest = (sentence: string) => refusal(400, JSON.stringify({ error: sentence }))

function page(...eventTypes: string[]) {
  const rows = eventTypes.map((eventType, i) => ({
    projectionId: `p-${i}`, eventId: `e-${i}`, eventType, visibilityScope: 'TENANT_TARGETED',
    targetOrgId: null, targetResourceId: null, actorId: null, actorPrimaryOrgId: null,
    occurredAt: '2026-03-10T12:00:00Z', correlationId: null, details: '-', projectedAt: '2026-03-10T12:00:00Z',
  }))
  return { ok: true, data: { rows, totalCount: rows.length, page: 1, pageSize: 50 } }
}

/** The page's message box, however it is marked up. */
const messageBox = () => document.querySelector('[role="alert"], .alert')

const field = (label: string) => screen.getByLabelText(label) as HTMLInputElement
const fill = (label: string, value: string) => fireEvent.change(field(label), { target: { value } })
const search = () => fireEvent.click(screen.getByRole('button', { name: 'Søg' }))

/** The page has loaded once, then the person searches and gets `answer`. */
async function searchAndGet(answer: unknown) {
  api.get.mockResolvedValueOnce(page())
  render(<AuditLogView />)
  await screen.findByText('Ingen rækker fundet')
  api.get.mockResolvedValueOnce(answer)
  fill('Fra dato', '2026-03-10')
  fill('Til dato', '2026-03-01')
  search()
  await waitFor(() => expect(messageBox()).not.toBeNull())
}

beforeEach(() => {
  api.get.mockReset()
})

describe('S154 RED the server\'s sentence is shown (C-9)', () => {
  it.each([FROM_AFTER_TO, UNREADABLE_DATE, OUTSIDE_RANGE])('400 "%s"', async (sentence) => {
    await searchAndGet(badRequest(sentence))

    expect(screen.getByText(sentence)).toBeInTheDocument()
    expect(document.body.textContent).not.toContain('{')
    expect(document.body.textContent).not.toContain('"error"')
  })
})

describe('S154 RED an answer the page cannot read gets the page\'s own Danish sentence', () => {
  it.each([
    ['not JSON', 400, '<html><body>Bad Request</body></html>'],
    ['an empty body', 400, 'HTTP 400'],
    ['JSON without a sentence', 400, '{"type":"https://tools.ietf.org/html/rfc9110","title":"Bad Request","status":400}'],
    ['a sentence that is not text', 400, '{"error":{"code":17}}'],
    ['a refused login scope', 403, 'HTTP 403'],
    ['a server fault', 500, 'HTTP 500'],
    ['no answer at all', 0, 'TypeError: Failed to fetch'],
  ])('%s', async (_name, status, raw) => {
    await searchAndGet(refusal(status, raw))

    const shown = document.body.textContent ?? ''
    expect(shown).not.toContain(raw)
    expect(shown).not.toMatch(/Bad Request|Failed to fetch|TypeError|HTTP \d|ietf|[{}<>]/)
    const sentence = messageBox()!.textContent!.trim()
    // Its wording is not ruled; it is a Danish sentence about what could not be done.
    expect(sentence).toMatch(/^[A-ZÆØÅ].*\.$/)
    expect(sentence).toMatch(/ikke|kunne|prøv/i)
  })
})

describe('S154 GUARD the page stays usable after a refusal', () => {
  // Mutation: the refusal clears the filter fields (setDateFrom('') beside setError).
  it('the filter fields keep what was typed', async () => {
    api.get.mockResolvedValueOnce(page())
    render(<AuditLogView />)
    await screen.findByText('Ingen rækker fundet')
    api.get.mockResolvedValueOnce(badRequest(FROM_AFTER_TO))
    fill('Hændelsestype', 'ProjectCreated')
    fill('Fra dato', '2026-03-10')
    fill('Til dato', '2026-03-01')
    fill('Aktør-ID', 'hr01')
    fill('Mål-org-ID', 'STY02')

    search()
    await waitFor(() => expect(messageBox()).not.toBeNull())

    expect(field('Hændelsestype').value).toBe('ProjectCreated')
    expect(field('Fra dato').value).toBe('2026-03-10')
    expect(field('Til dato').value).toBe('2026-03-01')
    expect(field('Aktør-ID').value).toBe('hr01')
    expect(field('Mål-org-ID').value).toBe('STY02')
    expect(screen.getByRole('button', { name: 'Søg' })).toBeEnabled()
  })

  // Mutation: the message is not cleared when a new search starts (setError(null) removed).
  it('a corrected date loads the list again and the message goes away', async () => {
    await searchAndGet(badRequest(FROM_AFTER_TO))
    expect(messageBox()!.textContent).toContain(FROM_AFTER_TO)

    api.get.mockResolvedValueOnce(page('ProjectCreated'))
    fill('Til dato', '2026-03-31')
    search()

    expect(await screen.findByText('ProjectCreated')).toBeInTheDocument()
    expect(messageBox()).toBeNull()
    expect(document.body.textContent).not.toContain(FROM_AFTER_TO)
    expect(api.get).toHaveBeenLastCalledWith('/api/admin/audit', {
      query: expect.objectContaining({ page: 1, from: '2026-03-10', to: '2026-03-31' }),
    })
  })
})

// TASK-15408 (the implementer's, not 15408-T's): rows and pager belong to the search that brought
// them. Red on the base: both stay under the message, beside filter values they do not match.
describe('S154 RED a refused or failed search takes the previous rows away', () => {
  it.each([
    ['refused', badRequest(FROM_AFTER_TO)],
    ['failed', refusal(0, 'TypeError: Failed to fetch')],
  ])('%s: no rows, no pager', async (_name, answer) => {
    const first = page('ProjectCreated')
    api.get.mockResolvedValueOnce({ ...first, data: { ...first.data, totalCount: 120 } })
    render(<AuditLogView />)
    await screen.findByText('ProjectCreated')
    expect(screen.getByText('Side 1 af 3')).toBeInTheDocument()

    api.get.mockResolvedValueOnce(answer)
    search()
    await waitFor(() => expect(messageBox()).not.toBeNull())

    expect(screen.queryByText('ProjectCreated')).toBeNull()
    expect(screen.queryByRole('table')).toBeNull()
    expect(screen.queryByText(/^Side \d/)).toBeNull()
    expect(screen.queryByRole('button', { name: 'Næste' })).toBeNull()
  })
})

// TASK-15408, Step 5a (the implementer's). StrictMode mounts twice, so two reads are out at once.
// Guard, mutation: the stale-response checks on `latestAuditRequestId` are removed.
describe('S154 GUARD a slow earlier answer never replaces a newer one', () => {
  it.each([
    ['a success', page('OlderEvent')],
    ['a failure', badRequest(FROM_AFTER_TO)],
  ])('%s that arrives last is dropped', async (_name, older) => {
    const answers: ((r: unknown) => void)[] = []
    api.get.mockImplementation(() => new Promise((resolve) => { answers.push(resolve) }))
    render(<StrictMode><AuditLogView /></StrictMode>)
    expect(answers).toHaveLength(2)

    await act(async () => { answers[1](page('NewerEvent')) })
    expect(screen.getByText('NewerEvent')).toBeInTheDocument()
    await act(async () => { answers[0](older) })

    expect(screen.getByText('NewerEvent')).toBeInTheDocument()
    expect(screen.queryByText('OlderEvent')).toBeNull()
    expect(messageBox()).toBeNull()
  })
})
