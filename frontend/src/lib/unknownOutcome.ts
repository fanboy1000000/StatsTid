/** A write with no answer (status 0) or a server fault may or may not be stored: a commit whose
    acknowledgement fails answers 500. Such a write is never reported as refused. */
export function isUnknownOutcome(status: number | undefined): status is number {
  return status !== undefined && (status === 0 || status >= 500)
}

/** `what` completes "det er uvist, om …", e.g. "kvoten blev gemt". */
export function unknownOutcomeText(status: number, what: string): string {
  const lead = status === 0 ? 'Intet svar fra serveren' : 'Serveren svarede med en fejl'
  return `${lead} – det er uvist, om ${what}.`
}
