// SPRINT-140 / TASK-14006 — small formatting helpers shared by the HR
// follow-up landing page and its process lists. Kept local to this page
// (not `lib/`) — nothing outside `admin/opfoelgning` consumes them.

/** Whole days from `fromIso` to `toIso` (both plain `YYYY-MM-DD` dates, the
    `date` format every follow-up response uses for `today` / the anchor
    fields). Parsed as UTC midnight so a date-only diff is never off by one
    from a viewer's local timezone. */
export function daysBetween(fromIso: string, toIso: string): number {
  const from = Date.parse(`${fromIso}T00:00:00Z`)
  const to = Date.parse(`${toIso}T00:00:00Z`)
  return Math.round((to - from) / 86_400_000)
}

/** "0 dage" / "1 dag" / "N dage" — Danish singular/plural. */
export function daysLabel(days: number): string {
  return days === 1 ? '1 dag' : `${days} dage`
}

/** A plain Danish date (`da-DK`) for a `date` or `date-time` string — used
    where no day-count is available at all (payout-pending carries no
    `today` reference to diff against). Falls back to the raw string if the
    value cannot be parsed, matching the codebase's other `formatDate`
    helpers (e.g. `WorklistList.tsx`). */
export function formatDaDate(iso: string): string {
  try {
    return new Date(iso).toLocaleDateString('da-DK')
  } catch {
    return iso
  }
}
