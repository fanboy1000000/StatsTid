import { describe, it, expect } from 'vitest'
import { readHours, formatDanishNumber, formatYearMonthWord } from '../locale'

// S146 / TASK-14608 (kind N — new helper) — the guarded month formatter behind the flex screens.
describe('formatYearMonthWord', () => {
  it('formats a well-formed month as lower-case Danish: 2026-09 -> september 2026', () => {
    expect(formatYearMonthWord('2026-09')).toBe('september 2026')
    expect(formatYearMonthWord('2026-01')).toBe('januar 2026')
    expect(formatYearMonthWord('2026-12')).toBe('december 2026')
  })

  it('returns null for month 0 and 13 (out of range)', () => {
    expect(formatYearMonthWord('2026-00')).toBeNull()
    expect(formatYearMonthWord('2026-13')).toBeNull()
  })

  it('returns null for garbage and never throws', () => {
    for (const bad of ['', 'garbage', '2026-9', '2026-09-01', '26-09', ' 2026-09', 'abcd-ef']) {
      expect(() => formatYearMonthWord(bad)).not.toThrow()
      expect(formatYearMonthWord(bad)).toBeNull()
    }
  })

  it('returns null for null and undefined', () => {
    expect(formatYearMonthWord(null)).toBeNull()
    expect(formatYearMonthWord(undefined)).toBeNull()
  })
})

describe('readHours', () => {
  it.each([
    ['7', 7], ['7,4', 7.4], ['7.4', 7.4], ['7,30', 7.3], ['7,456', 7.456], ['7.75', 7.75], ['0', 0], ['0,0', 0],
    ['7:30', 7.5], ['7:20', 7.33], ['0:00', 0], [' 7,5 ', 7.5], ['7,', 7], [',5', 0.5], ['-2', -2], ['-7:30', -7.5], ['.5', 0.5], ['.75', 0.75], ['24', 24], ['24:00', 24],
  ])('reads %s as %s', (text, hours) => {
    expect(readHours(text)).toEqual({ ok: true, hours })
  })

  it('reads empty text as no hours', () => {
    expect(readHours('')).toEqual({ ok: true, hours: null })
  })

  it.each([['7.30', 'Skriv 7,30 eller 7:30'], ['8.15', 'Skriv 8,15 eller 8:15'], ['.30', 'Skriv 0,30 eller 0:30'], ['-.30', 'Skriv 0,30 eller 0:30']])('refuses %s with its own text', (text, message) => {
    expect(readHours(text)).toEqual({ ok: false, message })
  })

  it.each(['730', '25', '24:30', '24,01'])('refuses %s as more than a day', (text) => {
    expect(readHours(text)).toEqual({ ok: false, message: 'Et døgn har højst 24 timer' })
  })

  it.each(['7:75', '7:', '7:3', ':30', '7,4,5', '1e2', 'abc', '7t', '-', ',', 'Infinity', '0x10'])('gives no value for %s', (text) => {
    expect(readHours(text)).toEqual({ ok: false, message: 'Skriv timer som 7,5 eller 7:30' })
  })
})

describe('formatDanishNumber', () => {
  it('uses a Danish comma and trims trailing ,0', () => {
    expect(formatDanishNumber(7)).toBe('7')
    expect(formatDanishNumber(7.4)).toBe('7,4')
  })

  it('respects the decimals argument', () => {
    expect(formatDanishNumber(5.92, 2)).toBe('5,92')
  })
})
