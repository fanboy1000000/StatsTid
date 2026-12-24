// The assign command's 409 for a new approver who would start before the earlier one's last day
// (plan PLAN-s157 contract K8, ruling 74).

export interface StartTooEarly {
  /** The first possible day, `yyyy-MM-dd`. */
  earliestDate: string
  /** The server's own Danish explanation, shown as it is. */
  message: string
}

/** What an offer says: whom it is for, then the server's message (ruling 95). */
export function offerText(approverName: string, message: string): string {
  return `Ny godkender: ${approverName}. ${message}`
}

/** Null for every other answer, and for one without a real day and a message; never throws. */
export function readStartTooEarly(status: number, body: unknown): StartTooEarly | null {
  if (status !== 409 || typeof body !== 'object' || body === null) return null
  if (!('error' in body) || body.error !== 'reporting_line_starts_too_early') return null
  if (!('earliestDate' in body) || !('message' in body)) return null
  const { earliestDate, message } = body
  if (typeof message !== 'string' || message === '') return null
  if (typeof earliestDate !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(earliestDate)) return null
  // The day must exist: `Date` reads 30 February as 2 March.
  const time = Date.parse(`${earliestDate}T00:00:00Z`)
  if (Number.isNaN(time) || !new Date(time).toISOString().startsWith(earliestDate)) return null
  return { earliestDate, message }
}
