// The organiser's screen's entrants (.ai/plans/scan-and-run.md, step 7), apart from the page so the wording can be
// tested without a map.

/** One entrant, as GET /sessions/{id}/entrants (or the admin one) sends it. */
export interface Entrant {
  userId: string
  raceNumber: string | null
  name: string | null
  displayName: string
  joinedAt: string
  state: 'not_started' | 'sharing' | 'stopped'
  notSeen: boolean
  lastSeenAt: string | null
  latitude: number | null
  longitude: number | null
}

/** "Sharing · 10 s ago", "Not seen · 18 min", "Not started", "Stopped · 1 h ago". */
export function stateWords(entrant: Entrant, now: number): string {
  const ago = entrant.lastSeenAt ? since(Date.parse(entrant.lastSeenAt), now) : null
  if (entrant.notSeen) return ago ? `Not seen · ${ago}` : 'Not seen since starting'
  switch (entrant.state) {
    case 'sharing': return ago ? `Sharing · ${ago} ago` : 'Sharing'
    case 'stopped': return ago ? `Stopped · ${ago} ago` : 'Stopped'
    default: return 'Not started'
  }
}

/** The name for a map label: the short name when there is one, otherwise just the first word of the name. */
export function mapName(name: string | null, shortName: string | null | undefined): string | null {
  const short = shortName?.trim()
  if (short) return short
  return name?.trim().split(/\s+/)[0] || null
}

/** Just the time since the last position, "10 s" or "3 min" or "1 h 4 min"; empty when there has been none. */
export function lastSeenWords(entrant: Entrant, now: number): string {
  return entrant.lastSeenAt ? since(Date.parse(entrant.lastSeenAt), now) : ''
}

function since(then: number, now: number): string {
  const seconds = Math.max(0, Math.round((now - then) / 1000))
  if (seconds < 60) return `${seconds} s`
  const minutes = Math.round(seconds / 60)
  if (minutes < 60) return `${minutes} min`
  const hours = Math.floor(minutes / 60)
  return `${hours} h ${minutes % 60} min`
}
