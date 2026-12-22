// The rules of the per-cell record (QUAL-312), one case each. The page tests show them end to end.
import { describe, it, expect } from 'vitest'
import { CellRecords } from '../cellRecords'

const K = 'DRIFT:2026-03-10'
const request = () => Promise.resolve()

/** A record with one write sent; returns the write's number. */
function sent(records: CellRecords, restore = false) {
  const seq = records.queue(K, restore)
  records.send(K, seq, request())
  records.departed(K, seq)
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
    expect(r.answer(K, first, 'stored')).toBe(true) // two were out: only a read says which is stored
    expect(r.unsettledKeys()).toEqual([K])
    r.read(K, null)
    expect(r.unsettledKeys()).toEqual([])
  })

  it('a new value replaces one that was never sent', () => {
    const r = new CellRecords()
    r.queue(K, false)
    r.answer(K, sent(r), 'stored')
    expect(r.unsettledKeys()).toEqual([])
  })

  it('a read cannot be used while a write is out, or once the cell has changed', () => {
    const r = new CellRecords()
    const seq = sent(r)
    expect(r.beginRead(K)).toBeNull()
    r.answer(K, seq, 'stored')
    const stamp = r.beginRead(K)
    expect(r.readable(K, stamp)).toBe(true)
    r.answer(K, sent(r), 'stored')
    expect(r.readable(K, stamp)).toBe(false)
  })
})

describe('when the month must be read, and the cell is unknown from then', () => {
  it('a restore that was not stored', () => {
    const r = new CellRecords()
    expect(r.answer(K, sent(r, true), 'refused')).toBe(true)
    expect(r.unknownKeys()).toEqual([K])
  })

  it('a lost write, at once, and until a read succeeds', () => {
    const r = new CellRecords()
    const first = sent(r)
    const retry = r.queue(K, false)
    r.answer(K, first, 'lost')
    expect(r.unknownKeys()).toEqual([K])
    r.send(K, retry, request())
    r.departed(K, retry)
    expect(r.answer(K, retry, 'stored')).toBe(true)
    expect(r.unsettledKeys()).toEqual([K])
    r.read(K, null)
    expect(r.unsettledKeys()).toEqual([])
  })

  it('two writes out at once, whatever they answer and in any order', () => {
    const r = new CellRecords()
    const [a, b] = [sent(r), sent(r)]
    expect(r.answer(K, a, 'stored')).toBe(false) // the other is still out
    expect(r.answer(K, b, 'refused')).toBe(true)
  })

  it('not a write answered before the load was asked for', () => {
    const r = new CellRecords()
    r.answer(K, sent(r), 'stored')
    r.loadBegins()
    r.hydrate()
    expect(r.unsettledKeys()).toEqual([])
  })

  it('not a write that only waits in the queue behind another', () => {
    const r = new CellRecords()
    const first = sent(r)
    const second = r.queue(K, false)
    r.send(K, second, request())
    r.answer(K, first, 'stored')
    r.departed(K, second)
    expect(r.answer(K, second, 'stored')).toBe(false)
  })

  // Found by the model test.
  it('a write that leaves before an older one has left', () => {
    const r = new CellRecords()
    const older = r.queue(K, false)
    r.send(K, older, request())
    const newer = sent(r)
    expect(r.answer(K, newer, 'stored')).toBe(false)
    r.departed(K, older)
    expect(r.answer(K, older, 'stored')).toBe(true)
  })

  it('a month loaded again while a write is out, or since the load began', () => {
    const r = new CellRecords()
    const seq = sent(r)
    r.hydrate()
    expect(r.answer(K, seq, 'stored')).toBe(true)
    r.read(K, null)

    r.loadBegins()
    r.answer(K, sent(r), 'stored') // sent and answered while the month loads
    r.hydrate()
    expect(r.unknownKeys()).toEqual([K])
  })

  it('one write at a time, stored or refused, leaves no doubt', () => {
    const r = new CellRecords()
    expect(r.answer(K, sent(r), 'stored')).toBe(false)
    expect(r.answer(K, sent(r), 'refused')).toBe(false)
    expect(r.unsettledKeys()).toEqual([])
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
  // Half of what is typed may be stored, but there is no known value from before to put back.
  it('a field entered while its value is unknown saves nothing back', () => {
    const r = new CellRecords()
    r.lose(K)
    r.enter(K, 8)
    r.input(K, 7, false, { value: 7 })
    r.input(K, 7, true)
    expect(r.leave(K, 'grid')).toBeNull()
  })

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

  it('a loaded month keeps a write that is out, and drops what was never sent', () => {
    const r = new CellRecords()
    sent(r)
    r.lose(K)
    r.queue('OTHER:2026-03-10', false)
    r.hydrate()
    expect(r.unsettledKeys()).toEqual([K])
    expect(r.unknownKeys()).toEqual([K])
  })
})

// What an unknown cell's field may show: only the person's own typed value.
describe('a typed value not confirmed as stored', () => {
  const typed = () => {
    const records = new CellRecords()
    const seq = records.queue(K, false)
    records.send(K, seq, new Promise(() => {}))
    records.departed(K, seq)
    return { records, seq }
  }

  it('is shown after a lost answer until a read answers or fails', () => {
    for (const done of [(r: CellRecords) => r.read(K, null), (r: CellRecords) => r.lose(K)]) {
      const { records, seq } = typed()
      records.answer(K, seq, 'lost')
      expect(records.unconfirmedKeys()).toEqual([K])
      done(records)
      expect(records.unconfirmedKeys()).toEqual([])
    }
  })

  it('is not shown after a lost restore, a refusal, or a month loaded while the write was out', () => {
    const records = new CellRecords()
    const restore = records.queue(K, true)
    records.send(K, restore, new Promise(() => {}))
    records.answer(K, restore, 'lost')
    expect(records.unconfirmedKeys()).toEqual([])
    const again = records.queue(K, false)
    expect(records.unconfirmedKeys()).toEqual([K]) // typed into an unknown cell
    records.answer(K, again, 'refused')
    expect(records.unconfirmedKeys()).toEqual([])

    const loaded = typed()
    loaded.records.hydrate()
    loaded.records.answer(K, loaded.seq, 'lost')
    expect(loaded.records.unconfirmedKeys()).toEqual([])
  })

  it('is not shown when the order of the writes is not proved and nothing waits', () => {
    const { records, seq } = typed()
    const newer = records.queue(K, false)
    records.send(K, newer, new Promise(() => {}))
    records.departed(K, newer)
    records.answer(K, seq, 'lost')
    expect(records.unconfirmedKeys()).toEqual([K])
    records.answer(K, newer, 'stored')
    expect(records.unknownKeys()).toEqual([K])
    expect(records.unconfirmedKeys()).toEqual([])
  })
})
