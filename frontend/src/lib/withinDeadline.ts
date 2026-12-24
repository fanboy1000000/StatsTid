/** How long a read or a write is waited for before it is given up on. */
export const DEADLINE_MS = 15_000

/** `work`'s answer, or `late` when none has come within the deadline. `work` is neither aborted
    nor replayed; what it answers later is the caller's to use or drop. */
export function withinDeadline<T, L = T>(work: Promise<T>, late: L): Promise<T | L> {
  let timer: ReturnType<typeof setTimeout> | undefined
  const deadline = new Promise<L>((resolve) => {
    timer = setTimeout(() => resolve(late), DEADLINE_MS)
  })
  return Promise.race([work, deadline]).finally(() => clearTimeout(timer))
}
