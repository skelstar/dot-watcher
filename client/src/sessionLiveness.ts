// How long after the last position a session still counts as live. Twice the slowest pace a phone sends at (Long trip
// on iPhone, every 5 minutes: ios/DotWatcher/DotWatcher/UpdatePace.swift), so it doesn't drop out between two posts.
// The same as the server's CasualStaleAfter.
export const LIVE_STALE_MS = 10 * 60 * 1000

export function isSessionLive(latestActivityMs: number | null, nowMs: number, staleMs: number = LIVE_STALE_MS): boolean {
  return latestActivityMs !== null && nowMs - latestActivityMs < staleMs
}
