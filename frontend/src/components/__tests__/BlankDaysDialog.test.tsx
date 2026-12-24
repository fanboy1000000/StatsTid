// S154 GATE — TASK-15409-T. The shared dialog for blank weekdays (plan PLAN-s154 contract K6, REF A2,
// A4, A8, criteria A-15 and A-16). Written before `lib/blankDays.ts` and `BlankDaysDialog.tsx` exist.
//
// Red conditions (each file present with an empty body: the parser returns null, the component
// renders nothing): every dialog test fails at `getByRole('dialog')`; every parser test fails at its
// accepted body (`expected null to deeply equal {…}`).
//
// Texts pinned word for word are the ones REF gives. The self text is REF A4's suggested text; the
// text for HR (`audience="other"`) has no wording in REF, so it is pinned only by what it must and
// must not say.
import { useRef, useState } from 'react'
import { render, screen, within, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { BlankDaysDialog } from '../BlankDaysDialog'
import { parseBlankDaysRefusal, type BlankDaysRefusal } from '../../lib/blankDays'
import {
  ahead,
  fiveDays,
  fourFridays,
  mixed,
  noAgreementConfiguration,
  noEmploymentRecord,
  noOfficeHours,
  offFlexScheme,
  type BlankDaysBody,
} from '../../test/blankDaysFixtures'

const refusalOf = (b: BlankDaysBody): BlankDaysRefusal => ({
  blankDays: b.blankDays,
  hoursUnderNorm: b.hoursUnderNorm,
})

function show(
  body: BlankDaysBody,
  { audience = 'self', busy = false }: { audience?: 'self' | 'other'; busy?: boolean } = {},
) {
  const onSendAnyway = vi.fn()
  const onClose = vi.fn()
  const element = (b: BlankDaysBody) => (
    <BlankDaysDialog
      refusal={refusalOf(b)}
      audience={audience}
      busy={busy}
      onSendAnyway={onSendAnyway}
      onClose={onClose}
    />
  )
  const view = render(element(body))
  const dialog = screen.getByRole('dialog')
  const rerender = (b: BlankDaysBody) => view.rerender(element(b))
  return { dialog, onSendAnyway, onClose, rerender }
}

const text = (el: HTMLElement) => (el.textContent ?? '').replace(/\s+/g, ' ')
const sendButton = (d: HTMLElement) => within(d).queryByRole('button', { name: 'Send alligevel' })
const backButton = (d: HTMLElement) => within(d).getByRole('button', { name: 'Tilbage' })

/** A day written in Danish: weekday (short or long), then the day of the month with its dot. */
const day = (weekday: 'man' | 'tir' | 'ons' | 'tor' | 'fre', n: number) => {
  const rest = { man: 'dag', tir: 's|sdag', ons: 'dag', tor: 's|sdag', fre: 'dag' }[weekday]
  return new RegExp(`\\b${weekday}(${rest})?\\.?[^0-9]{0,6}\\b${n}\\.`, 'i')
}

/** Nothing the person must never see: a machine date, a reason code, JSON, a field name. */
function expectNoMachineText(d: HTMLElement) {
  expect(text(d)).not.toMatch(/\d{4}-\d{2}-\d{2}/)
  expect(text(d)).not.toMatch(/no-employment-record|no-agreement-configuration|no-office-hours|\bahead\b/)
  expect(text(d)).not.toMatch(/[{}[\]"]|canAccept|blankDays|hoursUnderNorm|missingDays/)
}

describe('S154 GATE BlankDaysDialog — days that can be accepted (A-15)', () => {
  it('lists the four days as a list and says what they count under the norm', () => {
    const { dialog } = show(fourFridays)

    const items = within(within(dialog).getByRole('list')).getAllByRole('listitem')
    expect(items).toHaveLength(4)
    ;[6, 13, 20, 27].forEach((n, i) => expect(text(items[i])).toMatch(day('fre', n)))

    expect(text(dialog)).toContain('Du har ikke registreret noget på')
    expect(text(dialog)).toContain('Dagene tæller som 23,7 timer under din norm.')
    expect(text(dialog)).toContain('Var du syg eller på ferie, så registrér det først.')
    // The hours are a shortfall against the norm, never an amount taken from a balance (ruling plan-d1).
    expect(text(dialog)).not.toMatch(/fra (din )?flexsaldo/i)
    expect(sendButton(dialog)).toBeInTheDocument()
    expect(backButton(dialog)).toBeInTheDocument()
    expect(dialog).toHaveAccessibleName(/\S/)
    expectNoMachineText(dialog)
  })

  it('says nothing about hours when the days are off the flex scheme', () => {
    const { dialog } = show(offFlexScheme)

    expect(within(dialog).getAllByRole('listitem')).toHaveLength(2)
    expect(text(dialog)).not.toMatch(/timer|under din norm|\bnull\b/)
    expect(sendButton(dialog)).toBeInTheDocument()
    expectNoMachineText(dialog)
  })

  it('"Send alligevel" hands over exactly the dates shown, in order, and closes nothing itself', async () => {
    const { dialog, onSendAnyway, onClose } = show(fourFridays)

    await userEvent.click(sendButton(dialog)!)

    expect(onSendAnyway).toHaveBeenCalledTimes(1)
    expect(onSendAnyway).toHaveBeenCalledWith(['2026-03-06', '2026-03-13', '2026-03-20', '2026-03-27'])
    expect(onClose).not.toHaveBeenCalled()
  })

  it('a new refusal replaces the list, the hours and the dates that would be sent', async () => {
    const { rerender, onSendAnyway } = show(fourFridays)

    rerender(fiveDays)
    const dialog = screen.getByRole('dialog')
    expect(within(dialog).getAllByRole('listitem')).toHaveLength(5)
    expect(text(dialog)).toContain('29,6 timer under din norm')
    expect(text(dialog)).not.toContain('23,7')

    await userEvent.click(sendButton(dialog)!)
    expect(onSendAnyway).toHaveBeenCalledWith([
      '2026-03-06', '2026-03-13', '2026-03-18', '2026-03-20', '2026-03-27',
    ])
  })

  it('"Tilbage" closes and sends nothing', async () => {
    const { dialog, onSendAnyway, onClose } = show(fourFridays)

    await userEvent.click(backButton(dialog))

    expect(onClose).toHaveBeenCalledTimes(1)
    expect(onSendAnyway).not.toHaveBeenCalled()
  })

  it('while busy both buttons are disabled and do nothing', async () => {
    const { dialog, onSendAnyway, onClose } = show(fourFridays, { busy: true })

    expect(sendButton(dialog)).toBeDisabled()
    expect(backButton(dialog)).toBeDisabled()
    await userEvent.click(sendButton(dialog)!)
    await userEvent.click(backButton(dialog))
    expect(onSendAnyway).not.toHaveBeenCalled()
    expect(onClose).not.toHaveBeenCalled()
  })

  it('calls no server', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch')
    const { dialog } = show(fourFridays)

    await userEvent.click(sendButton(dialog)!)

    expect(fetchSpy).not.toHaveBeenCalled()
    fetchSpy.mockRestore()
  })
})

describe('S154 GATE BlankDaysDialog — a day that cannot be accepted (A-16)', () => {
  it('no employment record: the text names the day and says to contact HR; no "Send alligevel"', () => {
    const { dialog } = show(noEmploymentRecord)

    expect(text(dialog)).toMatch(/Der mangler oplysninger om din ansættelse den .{0,30}?\b9\..{0,20}?Kontakt HR\./)
    expect(sendButton(dialog)).not.toBeInTheDocument()
    expect(backButton(dialog)).toBeInTheDocument()
    expectNoMachineText(dialog)
  })

  it.each([
    ['no agreement configuration', noAgreementConfiguration, day('tir', 10)],
    ['no office hours', noOfficeHours, day('tor', 19)],
  ])('%s: says to contact HR, names the day, offers no "Send alligevel"', (_name, body, named) => {
    const { dialog } = show(body)

    expect(text(dialog)).toContain('Kontakt HR')
    expect(text(dialog)).toMatch(named)
    expect(sendButton(dialog)).not.toBeInTheDocument()
    expect(backButton(dialog)).toBeInTheDocument()
    expectNoMachineText(dialog)
  })

  it('a day still ahead: says when the month can be sent; no "Send alligevel"', () => {
    const { dialog } = show(ahead)

    expect(text(dialog)).toMatch(
      /Du kan først sende, når .{0,30}?\b27\..{0,20}?er gået, eller når du har registreret noget på dagen\./,
    )
    expect(text(dialog)).not.toContain('Kontakt HR')
    expect(sendButton(dialog)).not.toBeInTheDocument()
    expectNoMachineText(dialog)
  })

  it('one such day among days that could be accepted removes "Send alligevel", and every reason is told', () => {
    const { dialog } = show(mixed)

    const items = within(within(dialog).getByRole('list')).getAllByRole('listitem')
    expect(items.length).toBeGreaterThanOrEqual(4)
    for (const named of [day('fre', 6), day('man', 9), day('fre', 13), day('tir', 31)]) {
      expect(text(dialog)).toMatch(named)
    }
    expect(text(dialog)).toContain('Kontakt HR')
    expect(text(dialog)).toContain('Du kan først sende, når')
    expect(sendButton(dialog)).not.toBeInTheDocument()
    expectNoMachineText(dialog)
  })
})

describe('S154 GATE BlankDaysDialog — sending for somebody else (REF A8)', () => {
  it('shows the dates and hours without speaking of "your" month, and names the closing flex balance', async () => {
    const { dialog, onSendAnyway } = show(fourFridays, { audience: 'other' })

    const items = within(within(dialog).getByRole('list')).getAllByRole('listitem')
    expect(items).toHaveLength(4)
    ;[6, 13, 20, 27].forEach((n, i) => expect(text(items[i])).toMatch(day('fre', n)))
    expect(text(dialog)).toContain('23,7 timer')
    expect(text(dialog)).toMatch(/flexsaldo/i)
    expect(text(dialog)).not.toMatch(/Du har ikke registreret|din norm|din ansættelse|du har registreret/i)
    expectNoMachineText(dialog)

    await userEvent.click(sendButton(dialog)!)
    expect(onSendAnyway).toHaveBeenCalledWith(['2026-03-06', '2026-03-13', '2026-03-20', '2026-03-27'])
  })

  it('a day that cannot be accepted removes "Send alligevel" and is not worded as the reader\'s own', () => {
    const { dialog } = show(mixed, { audience: 'other' })

    for (const named of [day('man', 9), day('tir', 31)]) expect(text(dialog)).toMatch(named)
    expect(sendButton(dialog)).not.toBeInTheDocument()
    expect(backButton(dialog)).toBeInTheDocument()
    expect(text(dialog)).not.toMatch(/Du har ikke registreret|din norm|din ansættelse|du har registreret/i)
    expectNoMachineText(dialog)
  })
})

describe('S154 GATE BlankDaysDialog — keyboard', () => {
  function Page() {
    const [open, setOpen] = useState(false)
    return (
      <>
        <button onClick={() => setOpen(true)}>Send måneden</button>
        {open && (
          <BlankDaysDialog
            refusal={refusalOf(fourFridays)}
            audience="self"
            busy={false}
            onSendAnyway={() => {}}
            onClose={() => setOpen(false)}
          />
        )}
      </>
    )
  }

  it('takes the focus, closes on Escape, and gives the focus back to where it was', async () => {
    const user = userEvent.setup()
    render(<Page />)
    const opener = screen.getByRole('button', { name: 'Send måneden' })

    await user.click(opener)
    const dialog = screen.getByRole('dialog')
    await waitFor(() => expect(dialog).toContainElement(document.activeElement as HTMLElement))

    await user.keyboard('{Escape}')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await waitFor(() => expect(opener).toHaveFocus())
  })
})

// TASK-15409's own (not 15409-T's): a disabled button must not leave the focus on itself or on the page.
describe('BlankDaysDialog — focus while a send is in progress', () => {
  it('keeps the focus in the window, on nothing disabled', async () => {
    const element = (busy: boolean) => (
      <BlankDaysDialog
        refusal={refusalOf(fourFridays)}
        audience="self"
        busy={busy}
        onSendAnyway={() => {}}
        onClose={() => {}}
      />
    )
    const view = render(element(false))
    const dialog = screen.getByRole('dialog')
    await userEvent.click(sendButton(dialog)!)
    expect(sendButton(dialog)).toHaveFocus()

    view.rerender(element(true))

    expect(dialog).toContainElement(document.activeElement as HTMLElement)
    expect(document.activeElement).not.toBeDisabled()
  })
})

// TASK-15409's own (not 15409-T's).
describe('BlankDaysDialog — the element the page names', () => {
  it('is passed on to the window: it gets the focus back after closing', async () => {
    const user = userEvent.setup()
    function Page() {
      const [open, setOpen] = useState(false)
      const send = useRef<HTMLButtonElement>(null)
      return (
        <>
          <button ref={send}>Send måneden</button>
          {/* Stands for whatever has the focus when the answer arrives: not the send button. */}
          <button onClick={() => setOpen(true)}>answer</button>
          {open && (
            <BlankDaysDialog
              refusal={refusalOf(fourFridays)}
              audience="self"
              busy={false}
              onSendAnyway={() => {}}
              onClose={() => setOpen(false)}
              returnFocusTo={send}
            />
          )}
        </>
      )
    }
    render(<Page />)
    await user.click(screen.getByRole('button', { name: 'answer' }))
    await user.click(backButton(screen.getByRole('dialog')))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Send måneden' })).toHaveFocus())
  })
})

// TASK-15409's own (not 15409-T's).
describe('parseBlankDaysRefusal — a date that does not exist', () => {
  it.each(['2026-02-30', '2026-13-01', '2026-04-31', '2027-02-29', '2026-00-10'])('answers null for %s', (date) => {
    const bad = { ...fourFridays, blankDays: [{ date, canAccept: true, reason: null }] }
    expect(parseBlankDaysRefusal(422, JSON.stringify(bad))).toBeNull()
  })

  it('reads 29 February of a leap year', () => {
    const leap = { ...fourFridays, blankDays: [{ date: '2028-02-29', canAccept: true, reason: null }] }
    expect(parseBlankDaysRefusal(422, JSON.stringify(leap))?.blankDays[0].date).toBe('2028-02-29')
  })
})

describe('S154 GATE parseBlankDaysRefusal', () => {
  const parsed = refusalOf(fourFridays)
  const raw = JSON.stringify(fourFridays)

  it('reads the days and the hours from the real body', () => {
    expect(parseBlankDaysRefusal(422, raw)).toEqual(parsed)
    expect(parseBlankDaysRefusal(422, JSON.stringify(mixed))).toEqual(refusalOf(mixed))
    expect(parseBlankDaysRefusal(422, JSON.stringify(offFlexScheme))).toEqual(refusalOf(offFlexScheme))
  })

  it('answers null under any other status', () => {
    expect(parseBlankDaysRefusal(422, raw)).toEqual(parsed)
    for (const status of [0, 200, 409, 500, 503]) expect(parseBlankDaysRefusal(status, raw)).toBeNull()
  })

  it.each([
    ['nothing', ''],
    ['plain text', 'Unprocessable Entity'],
    ['an HTML page', '<html><body>502</body></html>'],
    ['cut-off JSON', raw.slice(0, 80)],
    ['the JSON null', 'null'],
    ['a JSON number', '42'],
    ['a JSON list', '[]'],
    ['another refusal', JSON.stringify({ kind: 'allocation', unbalancedDays: [] })],
    ['the month outside employment', JSON.stringify({ kind: 'employment-window', message: 'x' })],
    ['coverage without the days', JSON.stringify({ kind: 'coverage', missingDays: ['2026-03-06'] })],
    ['days that are not a list', JSON.stringify({ kind: 'coverage', blankDays: 'x', hoursUnderNorm: 1 })],
    ['days that are not days', JSON.stringify({ kind: 'coverage', blankDays: [null], hoursUnderNorm: 1 })],
    ['a day without a date', JSON.stringify({ kind: 'coverage', blankDays: [{ canAccept: true }], hoursUnderNorm: 1 })],
  ])('answers null for %s, and does not throw', (_name, bad) => {
    expect(parseBlankDaysRefusal(422, raw)).toEqual(parsed)
    expect(parseBlankDaysRefusal(422, bad)).toBeNull()
  })
})

// TASK-15411's (Step 5a).
describe('BlankDaysDialog — the name of the person', () => {
  const view = (audience: 'self' | 'other', personName?: string) =>
    render(
      <BlankDaysDialog
        refusal={refusalOf(fourFridays)}
        audience={audience}
        personName={personName}
        busy={false}
        onSendAnyway={() => {}}
        onClose={() => {}}
      />,
    )

  it('to HR the first sentence begins with the name, and the rest stays', () => {
    view('other', 'Mette Leaver')
    expect(screen.getByRole('dialog')).toHaveTextContent('Mette Leaver har ikke registreret noget på')
    expect(screen.getByRole('dialog')).toHaveTextContent('ændrer medarbejderens flexsaldo ved fratrædelsen')
  })

  it('to the employee the name changes nothing', () => {
    view('self', 'Mette Leaver')
    expect(screen.getByRole('dialog')).toHaveTextContent('Du har ikke registreret noget på')
    expect(screen.getByRole('dialog')).not.toHaveTextContent('Mette')
  })
})
