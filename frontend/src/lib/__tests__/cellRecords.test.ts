// The rules of the per-cell record (QUAL-312), one case each. The page tests show them end to end.
import { describe, it, expect } from 'vitest'
import { CellRecords } from '../cellRecords'

const K = 'DRIFT:2026-03-10'
const request = () => Promise.resolve()

/** A record with one write sent; returns the write's number. */
function sent(records: CellRecords, restore = false) {
  const seq = records.queue(K, restore)
  records.send(K, seq, request())
  return seq
}

describe('settled: no write unanswered and the value known', () => {
  it('a write is unsettled from the moment it waits until it is answered', () => {
    const r = new CellRecords()
    const seq = r.queue(K, false)
    expect(r.unsettledKeys()).toEqual([K])
    r.send(K, seq, request())
    expect(r.unsettledKeys()).toEqual([K])
    r.answer(K, seq, 'stored')
    expect(r.unsettledKeys()).toEqual([])
  })

  it('every unanswered write counts, not only the newest', () => {
    const r = new CellRecords()
    const first = sent(r)
    r.answer(K, sent(r), 'stored')
    expect(r.unsettledKeys()).toEqual([K])
    r.answer(K, first, 'stored')
    expect(r.unsettledKeys()).toEqual([])
  })

  it('a new value replaces one that was never sent', () => {
    const r = new CellRecords()
    r.queue(K, false)
    r.answer(K, sent(r), 'stored')
    expect(r.unsettledKeys()).toEqual([])
  })

  it('a read cannot be used while a write is out, or after a newer one', () => {
    const r = new CellRecords()
    const seq = sent(r)
    const stamp = r.newest(K)
    expect(r.readable(K, stamp)).toBe(false)
    r.answer(K, seq, 'stored')
    expect(r.readable(K, stamp)).toBe(true)
    r.answer(K, sent(r), 'stored')
    expect(r.readable(K, stamp)).toBe(false)
  })
})

describe('when the month must be read', () => {
  it('a restore that was not stored', () => {
    const r = new CellRecords()
    expect(r.answer(K, sent(r, true), 'refused')).toBe(true)
  })

  it('a restore after a lost write, also when it is stored', () => {
    const r = new CellRecords()
    const first = sent(r)
    const restore = sent(r, true)
    expect(r.answer(K, first, 'lost')).toBe(false) // the restore is still out
    expect(r.answer(K, restore, 'stored')).toBe(true)
  })

  it('a later value of the person\'s own answered as stored ends the doubt of a lost one', () => {
    const r = new CellRecords()
    r.answer(K, sent(r), 'lost')
    expect(r.answer(K, sent(r), 'stored')).toBe(false)
    expect(r.answer(K, sent(r, true), 'stored')).toBe(false)
  })

  it('an older write answered after a newer one was stored', () => {
    const r = new CellRecords()
    const first = sent(r)
    r.answer(K, sent(r), 'stored')
    expect(r.answer(K, first, 'stored')).toBe(true)
  })

  it('a refused write alone leaves no doubt', () => {
    const r = new CellRecords()
    expect(r.answer(K, sent(r), 'refused')).toBe(false)
  })
})

describe('a restore waits', () => {
  it('for every earlier write that was sent', () => {
    const r = new CellRecords()
    const [a, b] = [request(), request()]
    r.send(K, r.queue(K, false), a)
    r.send(K, r.queue(K, false), b)
    expect(r.earlier([K])).toBeUndefined()
    r.queue(K, true)
    expect(r.earlier([K])).toEqual([a, b])
  })
})

describe('the restore\'s time', () => {
  it('running out makes the value unknown, until the answer', () => {
    const r = new CellRecords()
    const seq = sent(r, true)
    r.overdue(K, seq)
    expect(r.unknownKeys()).toEqual([K])
    expect(r.answer(K, seq, 'stored')).toBe(true)
  })

  it('says nothing for an earlier restore', () => {
    const r = new CellRecords()
    const first = sent(r, true)
    r.answer(K, first, 'stored')
    sent(r, true)
    r.overdue(K, first)
    expect(r.unknownKeys()).toEqual([])
  })

  it('says nothing once a newer value owns the cell', () => {
    const r = new CellRecords()
    const restore = sent(r, true)
    sent(r)
    r.overdue(K, restore)
    expect(r.unknownKeys()).toEqual([])
  })
})

describe('the field and its text', () => {
  it('leaving with a text that cannot be saved gives back the value from before', () => {
    const r = new CellRecords()
    r.enter(K, 8)
    r.input(K, 7, false, { value: 7 })
    r.input(K, 7, true)
    r.setText(K, 'grid', '7:', 7)
    expect(r.leave(K, 'grid')).toEqual({ value: 8 })
    expect(r.text(K, 'grid', 8)).toMatchObject({ raw: '7:', marked: true })
    expect(r.leave(K, 'grid')).toBeNull()
  })

  it('the panel\'s text is separate, and goes to the grid when the panel closes', () => {
    const r = new CellRecords()
    r.setText(K, 'panel', 'x', 8)
    expect(r.text(K, 'grid', 8)).toBeUndefined()
    r.handOver('2026-03-10')
    expect(r.text(K, 'grid', 8)).toMatchObject({ raw: 'x', marked: true })
    expect(r.text(K, 'panel', 8)).toBeUndefined()
  })

  it('a value that cannot be known shows no text either', () => {
    const r = new CellRecords()
    r.setText(K, 'grid', 'x', 8)
    r.lose(K)
    expect(r.unreadableKeys(() => 8)).toEqual([])
  })

  it('a loaded month keeps a write that is out, and drops the rest', () => {
    const r = new CellRecords()
    sent(r)
    r.lose(K)
    r.queue('OTHER:2026-03-10', false)
    r.hydrate()
    expect(r.unsettledKeys()).toEqual([K])
    expect(r.unknownKeys()).toEqual([K])
  })
})
