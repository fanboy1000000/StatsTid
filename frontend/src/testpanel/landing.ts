// The blank page's landing, kept apart so it can be tested without running the page.
/** PC-14: where the login answer's role lands, with the month on the two pages that read it. */
export function landingPath(role: string, month: { year: number; month: number } | null): string {
  const query = month ? `?year=${month.year}&month=${month.month}` : ''
  if (role === 'Employee') return `/tid/registrering${query}`
  if (role === 'LocalLeader') return `/godkend/oversigt${query}`
  if (role === 'LocalHR') return '/admin/opfoelgning'
  return '/'
}
