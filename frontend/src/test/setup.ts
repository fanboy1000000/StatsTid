import '@testing-library/jest-dom/vitest'
import { afterEach } from 'vitest'

// The count of unanswered saves outlives a page on purpose (QUAL-337), so also a test: a save one
// test leaves unanswered must not be waited for by the next one's "Log ud". Imported after the
// test, so a test's own mocks apply.
afterEach(async () => {
  const pageSaves = await import('../lib/pageSaves')
  pageSaves.endLogin?.()
})
