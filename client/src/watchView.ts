// What a casual watch link returns (server: Controllers/WatchController.cs, CasualWatchView) and how the
// page describes it. Kept apart from the component so the wording and thresholds can be tested.

export interface WatchPositionDto {
  latitude: number
  longitude: number
  heading: number | null
  timestamp: string
  // The server's clock when it last heard from the runner; "last seen" is measured from this, never
  // from the phone's own timestamp, which can be wrong.
  receivedAt: string
  // Seconds until the next position is due when the server answered (0 once late), and the whole wait it
  // counts down from. Null when the phone didn't say; absent from an older server.
  nextUpdateInSeconds?: number | null
  updateIntervalSeconds?: number | null
}

export interface WatchViewDto {
  label: string
  ended: boolean
  live: boolean
  position: WatchPositionDto | null
  // The runner has loaded a GPX route; fetch it from /watch/{token}/route. Absent from an older server.
  hasRoute?: boolean
  // Set only for a trip link, which outlives each run (.ai/plans/trip-links.md).
  trip?: TripDto | null
}

export interface TripDto {
  expiresAt: string
  // Null while the person isn't out; changes with each run.
  runStartedAt: string | null
  // Only when they aren't out because their last run went silent, not because they stopped it.
  lastHeardAt: string | null
}

export type WatchState =
  | { kind: 'ended' }
  | { kind: 'notOut'; lastHeardAt: string | null; expiresAt: string }
  | { kind: 'waiting' }
  | { kind: 'live' }
  | { kind: 'stale'; lastSeenMs: number }

export function watchState(view: WatchViewDto, nowMs: number): WatchState {
  if (view.ended) return { kind: 'ended' }
  if (view.trip && !view.trip.runStartedAt) {
    return { kind: 'notOut', lastHeardAt: view.trip.lastHeardAt, expiresAt: view.trip.expiresAt }
  }
  if (!view.position) return { kind: 'waiting' }
  if (view.live) return { kind: 'live' }
  return { kind: 'stale', lastSeenMs: nowMs - Date.parse(view.position.receivedAt) }
}

/**
 * How much of the wait for the next position is left: 1 just after one, 0 once the next is due. Null when there
 * is nothing to count down to. Counted from when this browser got the answer, so its clock needn't be right.
 */
export function nextUpdateFraction(view: WatchViewDto, loadedAtMs: number, nowMs: number): number | null {
  const position = view.position
  if (view.ended || !view.live || !position) return null
  if (position.nextUpdateInSeconds == null || !position.updateIntervalSeconds) return null
  const elapsed = Math.max(0, nowMs - loadedAtMs) / 1000
  return Math.min(1, Math.max(0, (position.nextUpdateInSeconds - elapsed) / position.updateIntervalSeconds))
}

/** "just now", "42 s ago", "3 min ago", "2 hr 5 min ago". */
export function lastSeenText(ageMs: number): string {
  const seconds = Math.max(0, Math.round(ageMs / 1000))
  if (seconds < 10) return 'just now'
  if (seconds < 60) return `${seconds} s ago`
  const minutes = Math.floor(seconds / 60)
  if (minutes < 60) return `${minutes} min ago`
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60
  return rest === 0 ? `${hours} hr ago` : `${hours} hr ${rest} min ago`
}

/** "2:14 pm" today, "Tue, 30 Dec, 2:14 pm" on any other day, in the viewer's own time. */
export function clockText(iso: string, nowMs: number, locale?: string, timeZone?: string): string {
  const at = new Date(iso)
  const day = (d: Date) => d.toLocaleDateString('en-CA', { timeZone })
  const time: Intl.DateTimeFormatOptions = { hour: 'numeric', minute: '2-digit', timeZone }
  return day(at) === day(new Date(nowMs))
    ? at.toLocaleTimeString(locale, time)
    : at.toLocaleString(locale, { weekday: 'short', day: 'numeric', month: 'short', ...time })
}

// How late a position may be before the status line says when the last one came. The page polls every 10 s, so
// most positions show up a little after they are due.
const LATE_AFTER_MS = 15_000

/**
 * The status line under the map, from the state of the link. While the dot's ring is counting down
 * (`ringIntervalSeconds`, the whole wait; null when there is no ring) the line is just "Live", until a position is late.
 */
export function statusLine(
  state: WatchState, nowMs: number, receivedAt: string | null, ringIntervalSeconds: number | null = null,
): string {
  switch (state.kind) {
    case 'ended':
      return 'This run has ended'
    case 'notOut':
      return state.lastHeardAt
        ? `Not out right now · last heard from ${lastSeenText(nowMs - Date.parse(state.lastHeardAt))}`
        : 'Not out right now'
    case 'waiting':
      return 'Waiting for the first position…'
    case 'live': {
      if (!receivedAt) return 'Live'
      const ageMs = nowMs - Date.parse(receivedAt)
      if (ringIntervalSeconds && ageMs < ringIntervalSeconds * 1000 + LATE_AFTER_MS) return 'Live'
      return `Live · updated ${lastSeenText(ageMs)}`
    }
    case 'stale':
      return `Not updating · last seen ${lastSeenText(state.lastSeenMs)}`
  }
}
