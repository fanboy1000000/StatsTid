/** How long a read or a write is waited for before it is given up on. */
export const DEADLINE_MS = 15_000

/** `work`'s answer, or `late` when none has come within the deadline. `work` is neither aborted
    nor replayed; what it answers later is the caller's to use or drop. `gone` ends the wait at
    once, with `late` and no timer left: the one who waited has left. */
export function withinDeadline<T, L = T>(work: Promise<T>, late: L, gone?: AbortSignal): Promise<T | L> {
  let timer: ReturnType<typeof setTimeout> | undefined
  let end: (() => void) | undefined
  const deadline = new Promise<L>((resolve) => {
    end = () => resolve(late)
    if (gone?.aborted) return end()
    timer = setTimeout(end, DEADLINE_MS)
    gone?.addEventListener('abort', end, { once: true })
  })
  return Promise.race([work, deadline]).finally(() => {
    clearTimeout(timer)
    if (end) gone?.removeEventListener('abort', end)
  })
}
