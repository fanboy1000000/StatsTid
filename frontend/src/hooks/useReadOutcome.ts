import { useState } from 'react'

/** What a read has told so far. The hooks in `useAdmin` clear `error` when they read again and
    start out as neither reading nor read, so both are remembered here: `failed` stays until a read
    succeeds (so "Prøv igen" stays on screen meanwhile), and `succeeded` is true only after one has. */
export function useReadOutcome(loading: boolean, error: string | null): { failed: boolean; succeeded: boolean } {
  const [started, setStarted] = useState(false)
  const [failed, setFailed] = useState(false)
  if (loading && !started) setStarted(true)
  const answered = started && !loading && error === null
  const nowFailed = error !== null || (failed && !answered)
  if (nowFailed !== failed) setFailed(nowFailed)
  return { failed: nowFailed, succeeded: answered && !nowFailed }
}
