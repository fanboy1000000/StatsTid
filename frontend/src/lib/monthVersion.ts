// The month's version (C1, C2; QUAL-309): what a screen says when the month moved.

/** The refusal of an approve, reject or reopen sent for an old version (412), in the screens' words. */
export const MONTH_CHANGED = 'Måneden er ændret, siden du åbnede den'

/** The server's sentence when a read answered 409 `month_changing` (the month kept changing while it
    was read), else null. `error` is the raw response text the api client returns. */
export function monthChangingMessage(error: string | null | undefined): string | null {
  if (!error) return null
  try {
    const body = JSON.parse(error) as { error?: unknown; message?: unknown } | null
    return body?.error === 'month_changing' && typeof body.message === 'string' ? body.message : null
  } catch {
    return null
  }
}
