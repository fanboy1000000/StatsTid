// S152 ruling 102 — a write an earlier page sent, entered in a new page's records.
import { describe, it, expect } from 'vitest'
import { CellRecords } from '../cellRecords'

describe('CellRecords.adopt', () => {
  it('leaves the cell unknown, and a read begun before it can no longer say what is stored', () => {
    const records = new CellRecords()
    const mark = records.beginRead('DRIFT:2026-03-05')
    const seq = records.adopt('DRIFT:2026-03-05', new Promise(() => {}))
    expect(records.readable('DRIFT:2026-03-05', mark)).toBe(false)
    expect(records.unknownKeys()).toEqual(['DRIFT:2026-03-05'])
    expect(records.unconfirmedKeys()).toEqual([])
    expect(records.beginRead('DRIFT:2026-03-05')).toBeNull()
    // Answered: now the month is to be read.
    expect(records.answer('DRIFT:2026-03-05', seq, 'stored')).toBe(true)
  })
})
