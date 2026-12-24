import { forceTestTimeZone, restoreTestTimeZone } from './testTimeZone'

const env = (globalThis as unknown as { process: { env: Record<string, string | undefined> } }).process.env
const offset = () => new Date(2026, 0, 1).getTimezoneOffset()

// Mutation: restoreTestTimeZone only deletes `TZ`, which leaves Node in the forced zone.
it('puts the zone back when TZ was not set', () => {
  const given = env.TZ
  delete env.TZ
  const before = offset()
  try {
    const previous = forceTestTimeZone('Pacific/Kiritimati')
    expect(offset()).toBe(-14 * 60)
    restoreTestTimeZone(previous)
    expect(offset()).toBe(before)
  } finally {
    if (given !== undefined) env.TZ = given
  }
})
