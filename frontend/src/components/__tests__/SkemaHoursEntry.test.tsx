// S152 AC-1 (QUAL-312): a typed hours text is read whole or not at all, in the grid cells and in the
// day panel's project fields. March 2026: Mar 2 = Monday.
import { render, fireEvent, screen } from '@testing-library/react'
import { useState } from 'react'
import { SkemaGrid } from '../SkemaGrid'
import { SkemaDayPanel } from '../SkemaDayPanel'
import { CalendarTestProvider } from '../../test/renderWithCalendar'
import type { SkemaRow } from '../../types'

const ROWS: SkemaRow[] = [{ type: 'project', key: 'DRIFT', label: 'Drift' }]
const DOT_MESSAGE = 'Skriv 7,30 eller 7:30'
const GENERIC_MESSAGE = 'Skriv timer som 7,5 eller 7:30'

const LIMIT_MESSAGE = 'Et døgn har højst 24 timer'

const READABLE: [string, number][] = [['7,5', 7.5], ['7.5', 7.5], ['7:30', 7.5], ['7:20', 7.33]]
const UNREADABLE: [string, string][] = [
  ['7.30', DOT_MESSAGE],
  ['7:75', GENERIC_MESSAGE],
  ['7:', GENERIC_MESSAGE],
  ['7,4,5', GENERIC_MESSAGE],
  ['1e2', GENERIC_MESSAGE],
  ['abc', GENERIC_MESSAGE],
  ['.30', 'Skriv 0,30 eller 0:30'],
  ['730', LIMIT_MESSAGE],
  ['25', LIMIT_MESSAGE],
  ['24:30', LIMIT_MESSAGE],
]

function GridHarness({ onCellChange, initial }: { onCellChange: (h: number | null) => void; initial?: number }) {
  const [cells, setCells] = useState(
    new Map<string, number>(initial === undefined ? [] : [['DRIFT:2026-03-02', initial]]),
  )
  return (
    <CalendarTestProvider today="2026-03-15">
      <SkemaGrid
        year={2026}
        month={3}
        rows={ROWS}
        cellValues={cells}
        readOnly={false}
        onCellChange={(rowKey, date, hours) => {
          onCellChange(hours)
          setCells((prev) => {
            const next = new Map(prev)
            if (hours === null) next.delete(`${rowKey}:${date}`)
            else next.set(`${rowKey}:${date}`, hours)
            return next
          })
        }}
      />
    </CalendarTestProvider>
  )
}

function PanelHarness({ onAllocationChange }: { onAllocationChange: (h: number | null) => void }) {
  const [allocations, setAllocations] = useState(new Map<string, number>())
  return (
    <SkemaDayPanel
      open
      date="2026-03-02"
      periods={[{ id: 'p1', from: '08:00', to: '16:00' }]}
      projectRows={[{ key: 'DRIFT', label: 'Drift' }]}
      allocations={allocations}
      dailyNorm={7.4}
      servedDay={undefined}
      dayCells={{ absence: 0, wholeDay: false, allocated: 0 }}
      monthWorkTime={[]}
      onPeriodsChange={vi.fn()}
      onAllocationChange={(_date, key, hours) => {
        onAllocationChange(hours)
        setAllocations((prev) => {
          const next = new Map(prev)
          if (hours === null) next.delete(key)
          else next.set(key, hours)
          return next
        })
      }}
      onClose={vi.fn()}
      onOpenManager={vi.fn()}
    />
  )
}

function type(input: HTMLInputElement, value: string) {
  fireEvent.focus(input)
  fireEvent.change(input, { target: { value } })
}

afterEach(() => {
  document.body.style.overflow = ''
})

describe.each([
  ['grid cell', 'Drift dag 2', (spy: (h: number | null) => void) => <GridHarness onCellChange={spy} />],
  ['day panel field', 'Drift', (spy: (h: number | null) => void) => <PanelHarness onAllocationChange={spy} />],
] as const)('AC-1 %s', (_name, label, ui) => {
  const field = () => screen.getByLabelText(label) as HTMLInputElement

  it.each(READABLE)('reads %s as %s', (text, hours) => {
    const spy = vi.fn()
    render(ui(spy))
    type(field(), text)
    expect(spy.mock.calls).toEqual([[hours]])
    expect(field().getAttribute('aria-invalid')).toBeNull()
  })

  it.each(UNREADABLE)('refuses %s: marked, kept as typed, not passed on', (text, message) => {
    const spy = vi.fn()
    render(ui(spy))
    type(field(), text)
    fireEvent.blur(field())
    expect(spy).not.toHaveBeenCalled()
    expect(field().value).toBe(text)
    expect(field().getAttribute('aria-invalid')).toBe('true')
    expect(screen.getByRole('alert').textContent).toContain(message)
    expect(field().getAttribute('aria-describedby')).toContain(screen.getByRole('alert').id)
  })

  it('says nothing while the person is still typing, and marks the field when it is left', () => {
    render(ui(vi.fn()))
    fireEvent.focus(field())
    for (const text of ['7', '7:', '7:3']) {
      fireEvent.change(field(), { target: { value: text } })
      expect(field().getAttribute('aria-invalid')).toBeNull()
      expect(screen.queryByRole('alert')).toBeNull()
    }
    fireEvent.blur(field())
    expect(field().getAttribute('aria-invalid')).toBe('true')
    expect(screen.getByRole('alert').textContent).toContain(GENERIC_MESSAGE)
  })

  it('a marked field loses the mark as soon as its text can be read, until it is left again', () => {
    render(ui(vi.fn()))
    type(field(), 'abc')
    fireEvent.blur(field())
    fireEvent.focus(field())
    fireEvent.change(field(), { target: { value: 'abcd' } })
    expect(field().getAttribute('aria-invalid')).toBe('true')
    for (const text of ['7', '7:']) {
      fireEvent.change(field(), { target: { value: text } })
      expect(field().getAttribute('aria-invalid')).toBeNull()
      expect(screen.queryByRole('alert')).toBeNull()
    }
    fireEvent.blur(field())
    expect(field().getAttribute('aria-invalid')).toBe('true')
  })

  it('a refused text is still there on the next focus, and a readable one replaces it', () => {
    const spy = vi.fn()
    render(ui(spy))
    type(field(), 'abc')
    fireEvent.blur(field())
    fireEvent.focus(field())
    expect(field().value).toBe('abc')
    fireEvent.change(field(), { target: { value: '7:30' } })
    fireEvent.blur(field())
    expect(spy.mock.calls).toEqual([[7.5]])
    expect(field().value).toBe('7,5')
    expect(field().getAttribute('aria-invalid')).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  // AC-2: the field was empty before, so leaving it unreadable passes "empty" on again.
  it('a text refused after an earlier readable one stays as typed; the value from before is passed on again', () => {
    const spy = vi.fn()
    render(ui(spy))
    type(field(), '7')
    fireEvent.change(field(), { target: { value: '7:' } })
    fireEvent.blur(field())
    expect(spy.mock.calls).toEqual([[7], [null]])
    expect(field().value).toBe('7:')
  })
})

describe('AC-1 grid: no green flash for a refused text', () => {
  it('leaving the cell with 7.30 over a stored 8 does not mark it as changed', () => {
    const spy = vi.fn()
    render(<GridHarness onCellChange={spy} initial={8} />)
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    type(input, '7.30')
    fireEvent.blur(input)
    expect((input.closest('td') as HTMLElement).className).not.toContain('recent')
  })
})

describe('AC-1 grid: a blocked full-day cell saved nothing', () => {
  it('gives no green flash on leaving', () => {
    const spy = vi.fn()
    render(
      <CalendarTestProvider today="2026-03-15">
        <SkemaGrid
          year={2026}
          month={3}
          rows={[{ type: 'absence', key: 'CARE_DAY', label: 'Omsorgsdage', fullDayOnly: true }]}
          cellValues={new Map()}
          readOnly={false}
          onCellChange={spy}
        />
      </CalendarTestProvider>,
    )
    const input = screen.getByLabelText('Omsorgsdage dag 2') as HTMLInputElement
    type(input, '3')
    fireEvent.blur(input)
    expect(spy).not.toHaveBeenCalled()
    expect((input.closest('td') as HTMLElement).className).not.toContain('recent')
  })
})

// A replaced text is forgotten: it must not return when the stored value goes back to what it was
// typed over.
describe.each([
  ['grid cell', 'Drift dag 2', (stored: number | undefined) => (
    <CalendarTestProvider today="2026-03-15">
      <SkemaGrid year={2026} month={3} rows={ROWS} readOnly={false} onCellChange={vi.fn()}
        cellValues={new Map(stored === undefined ? [] : [['DRIFT:2026-03-02', stored]])} />
    </CalendarTestProvider>
  )],
  ['day panel field', 'Drift', (stored: number | undefined) => (
    <SkemaDayPanel open date="2026-03-02" periods={[{ id: 'p1', from: '08:00', to: '16:00' }]}
      projectRows={[{ key: 'DRIFT', label: 'Drift' }]}
      allocations={new Map(stored === undefined ? [] : [['DRIFT', stored]])}
      dailyNorm={7.4} servedDay={undefined} dayCells={{ absence: 0, wholeDay: false, allocated: 0 }}
      monthWorkTime={[]} onPeriodsChange={vi.fn()} onAllocationChange={vi.fn()} onClose={vi.fn()} onOpenManager={vi.fn()} />
  )],
] as const)('AC-1 %s: a replaced text never comes back', (_name, label, ui) => {
  it('abc, then 5 stored, then cleared: empty and unmarked', () => {
    const { rerender } = render(ui(undefined))
    const field = () => screen.getByLabelText(label) as HTMLInputElement
    type(field(), 'abc')
    fireEvent.blur(field())
    rerender(ui(5))
    expect(field().value).toBe('5')
    rerender(ui(undefined))
    expect(field().value).toBe('')
    expect(field().getAttribute('aria-invalid')).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })
})
