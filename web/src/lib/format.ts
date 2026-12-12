export const fmtDateTime = (s: string | null) =>
  s ? new Date(s).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' }) : '—'

/** Times typed into the old spreadsheet carry no time zone and are stored as written. Show them as written, never shifted to the viewer's zone. */
export const fmtLegacyTime = (s: string | null) => {
  if (!s) return '—'
  const d = new Date(s)
  const p = (n: number) => String(n).padStart(2, '0')
  return `${d.getUTCFullYear()}-${p(d.getUTCMonth() + 1)}-${p(d.getUTCDate())} ${p(d.getUTCHours())}:${p(d.getUTCMinutes())}`
}

/** "in 33 days", "today", "passed 3 days ago" for a yyyy-MM-dd date, counted in whole calendar days. */
export function relativeDay(date: string, now = new Date()): string {
  const [y, m, d] = date.split('-').map(Number)
  const days = Math.round((Date.UTC(y, m - 1, d) - Date.UTC(now.getFullYear(), now.getMonth(), now.getDate())) / 86_400_000)
  if (days === 0) return 'today'
  const n = Math.abs(days), unit = n === 1 ? 'day' : 'days'
  return days > 0 ? `in ${n} ${unit}` : `passed ${n} ${unit} ago`
}

/** "15 Jan 2027" from a yyyy-MM-dd date, without any timezone shift. */
export function fmtDate(date: string): string {
  const [y, m, d] = date.split('-').map(Number)
  return new Date(Date.UTC(y, m - 1, d)).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
}

/** The initials for a name, for forms that ask for them ("Maya Sen" gives "MS"). */
export const initialsOf = (name: string) => name.split(/\s+/).filter(Boolean).map(w => w[0]!.toUpperCase()).join('').slice(0, 4)
