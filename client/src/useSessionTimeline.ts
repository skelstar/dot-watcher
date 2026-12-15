import { useEffect, useMemo, useRef, useState } from 'react'
import type { RunnerPosition } from './types.ts'
import {
  earliestActivityMs,
  findAdaptiveCountdowns,
  findGpsSignalLoss,
  findLastSeenMs,
  findRunnersWithGap,
  findRunnersWithLowBattery,
  findSleepingRunners,
  findUltraConstrainedRunners,
  isRangeCovered,
  latestActivityMs,
  livePollingError,
  maxOrNull,
  mergeIntoByRunner,
  mergeRange,
  nextPositionAfterMs,
  previousPositionBeforeMs,
  parseNdjson,
  positionsAtCutoff,
  type RunnerCountdown,
  type TimeRange,
} from './useSessionTimelineLogic.ts'
import { isSessionLive, LIVE_STALE_MS } from './sessionLiveness.ts'
import { apiHeaders } from './apiHeaders.ts'
import { usePageVisible } from './usePageVisible.ts'

const TICK_MS = 100
const WINDOW_MS = 10 * 60 * 1000 // default backward-fetch window when scrubbing into uncached history
const DRAG_SETTLE_MS = 500 // how long to wait after the user releases the scrubber before fetching
const SKIP_LOOKAHEAD_MS = 15 * 60 * 1000 // forward-search step when skipping to the next position

// Mirrors the hardcoded `interval` in ios/DotWatcher/DotWatcher/LocationManager.swift:154 —
// phones snap their sends to wall-clock boundaries (:00/:15/:30/:45 for 15s, via the same
// epoch-floor math as that file's `nextPostAt`), so polling shortly after each boundary reliably
// catches fresh data instead of polling on an arbitrary independent phase. This is expected to
// become configurable per-race later (e.g. 5 min for long races); when it does, this needs to
// come from the session/server, not stay a fixed client-side assumption — and if different
// runners in the same session could ever use different intervals, a single shared boundary
// target here won't cleanly serve all of them.
const PHONE_SEND_INTERVAL_MS = 15_000
const POLL_BOUNDARY_BUFFER_MS = 2_000 // grace period for the phone's POST to land before we fetch

// The next moment the client should poll: the first phone-send boundary after `now`, plus the
// buffer above. Recomputed fresh each cycle (see the live-poll effect) rather than accumulated
// from a fixed-period timer, the same self-correcting approach as LocationManager's tracking loop.
function msUntilNextPollBoundary(nowMs: number): number {
  const nextBoundary = (Math.floor(nowMs / PHONE_SEND_INTERVAL_MS) + 1) * PHONE_SEND_INTERVAL_MS
  return nextBoundary + POLL_BOUNDARY_BUFFER_MS - nowMs
}

export interface SessionTimelineState {
  positions: RunnerPosition[][] | undefined
  // Every position loaded so far (not just the latest per runner at the playhead), flattened.
  allPositions: RunnerPosition[]
  following: boolean
  scrubTimeMs: number | null
  runStartMs: number | null
  nowMs: number
  virtualNowMs: number
  isLive: boolean
  lastActivityMs: number | null
  pollIntervalMs: number
  runnersWithGpsSignalLoss: Set<string>
  runnersWithGap: Set<string>
  runnersSleeping: Set<string>
  runnersUltraConstrained: Set<string>
  runnerBatteryStatus: Map<string, 'low' | 'critical'>
  runnerCountdowns: Map<string, RunnerCountdown>
  runnerLastSeenMs: Map<string, number>
  playing: boolean
  speed: number
  loading: boolean
  error: string | null
  invalidInvite: boolean
  /** True while replaying (not following live) with a later position still ahead. */
  canSkip: boolean
  skipping: boolean
  skipToNextPosition: () => void
  /** Steps the playhead back to the position before the current one (or the last one, when following). */
  skipToPreviousPosition: () => void
  dragTo: (ms: number) => void
  dragEnd: () => void
  goLive: () => void
  play: () => void
  pause: () => void
  setSpeed: (speed: number) => void
}

/**
 * Where a timeline's positions come from. A session's map uses its invite code (inviteTimelineSource):
 * live only for watchers, with the recording for a signed-in admin. The admin page replays a Go run
 * through the admin endpoints instead.
 */
export interface TimelineSource {
  /** `${recordingBase}/recording` (NDJSON, windowed by since/until) and `/recording/meta` must exist.
   *  Null for a live-only source: nothing is fetched from the past and there is no replay. */
  recordingBase: string | null
  /** Polled for the latest positions while following live. Null for a replay-only source, which is
   *  then never treated as live: it rests at the start and the scrubber ends at the last position. */
  liveUrl: string | null
  headers: Record<string, string>
}

/** `adminToken`: a checked admin token, which adds replay. Null for a watcher, who sees the session live only. */
export function inviteTimelineSource(
  serverUrl: string,
  inviteCode: string | null,
  adminToken: string | null,
): TimelineSource | null {
  if (!inviteCode) return null
  const base = `${serverUrl}/session-invites/${inviteCode}`
  return {
    recordingBase: adminToken ? base : null,
    liveUrl: `${base}/locations`,
    headers: adminToken ? apiHeaders(adminToken, 'web-admin') : apiHeaders(),
  }
}

export function useSessionTimeline(source: TimelineSource | null): SessionTimelineState {
  const active = Boolean(source)
  const pageVisible = usePageVisible()

  const [byRunner, setByRunner] = useState<Map<string, RunnerPosition[]>>(new Map())
  const [fetchedRanges, setFetchedRanges] = useState<TimeRange[]>([])
  const [runStartMs, setRunStartMs] = useState<number | null>(null)
  const [metaLatestMs, setMetaLatestMs] = useState<number | null>(null)
  const [nowMs, setNowMs] = useState<number>(() => Date.now())
  const [scrubTimeMs, setScrubTimeMs] = useState<number | null>(null)
  const [playing, setPlaying] = useState(false)
  const [speed, setSpeed] = useState(10)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [invalidInvite, setInvalidInvite] = useState(false)

  // Falls back to the earliest live-polled position when the one-shot recording/meta fetch
  // missed the run (e.g. it 404'd because the viewer loaded before the runner's first ping,
  // and that fetch is never retried) — otherwise the scrubber would stay hidden for the rest
  // of the page's lifetime even once real position data starts arriving.
  const effectiveRunStartMs = runStartMs ?? earliestActivityMs(byRunner)

  const speedRef = useRef(speed)
  speedRef.current = speed
  const playingRef = useRef(false)
  const settleTimerRef = useRef<ReturnType<typeof setTimeout>>()
  const fetchedRangesRef = useRef<TimeRange[]>([])
  fetchedRangesRef.current = fetchedRanges
  const inFlightRef = useRef<Set<string>>(new Set())
  const byRunnerRef = useRef(byRunner)
  byRunnerRef.current = byRunner
  const skippingRef = useRef(false)
  const [skipping, setSkipping] = useState(false)

  // Live-polling and scrub-driven window fetches both refetch overlapping ranges by design
  // (e.g. every live poll re-requests the same "latest position" endpoint), so logging every
  // update as it arrives would print the same points repeatedly. Tracking what's already been
  // logged per runner keeps the debug output to one line per genuinely new location.
  const loggedTimestampsRef = useRef<Map<string, Set<string>>>(new Map())
  function logNewPositions(updates: RunnerPosition[]) {
    for (const p of updates) {
      let seen = loggedTimestampsRef.current.get(p.runnerName)
      if (!seen) {
        seen = new Set()
        loggedTimestampsRef.current.set(p.runnerName, seen)
      }
      if (seen.has(p.timestamp)) continue
      seen.add(p.timestamp)
      console.debug(`[location] ${p.runnerName} lat=${p.latitude} lon=${p.longitude} heading=${p.heading} timestamp=${p.timestamp}`)
    }
  }

  const recordingBase = source?.recordingBase ?? null
  const liveUrl = source?.liveUrl ?? null
  const headers = source?.headers ?? {}

  // Reset all cached state when switching sessions/invites.
  useEffect(() => {
    setByRunner(new Map())
    setFetchedRanges([])
    setRunStartMs(null)
    setMetaLatestMs(null)
    setScrubTimeMs(null)
    setPlaying(false)
    setError(null)
    setInvalidInvite(false)
  }, [recordingBase, liveUrl])

  // Fetch scrubbable-range metadata once per session/invite so the scrubber can render a real
  // left bound before any position data has been fetched.
  useEffect(() => {
    if (!active || !recordingBase) return
    let cancelled = false

    fetch(`${recordingBase}/recording/meta`, { headers })
      .then(res => {
        if (cancelled) return null
        if (res.status === 404) return null
        if (!res.ok) throw new Error(`Failed to load recording metadata: HTTP ${res.status}`)
        return res.json()
      })
      .then(meta => {
        if (cancelled || !meta) return
        if (meta.runStartTimestamp) setRunStartMs(new Date(meta.runStartTimestamp).getTime())
        if (meta.latestTimestamp) setMetaLatestMs(new Date(meta.latestTimestamp).getTime())
      })
      .catch(err => {
        if (!cancelled) console.error('[useSessionTimeline] meta fetch failed', err)
      })

    return () => { cancelled = true }
  }, [active, recordingBase]) // eslint-disable-line react-hooks/exhaustive-deps

  // Independent wall clock, decoupled from poll success/failure. Previously `nowMs` was only
  // advanced inside a successful poll response, so a stalled poll (network blip, throttled
  // background tab, anything) froze `nowMs` at its last successful value — leaving `isLive`
  // stuck showing whatever it was right before the outage instead of correctly going stale.
  useEffect(() => {
    if (!active) return
    const id = setInterval(() => setNowMs(Date.now()), 1000)
    return () => clearInterval(id)
  }, [active])

  // Live-follow polling — only runs while following (scrubTimeMs === null) and the page is
  // actually visible. Pausing on hidden/backgrounded/locked (rather than just slowing down)
  // stops wasted requests outright; re-showing the page re-runs this effect, which fetches
  // immediately and resumes from the next aligned boundary, so the view catches back up right
  // away. Schedules itself via a self-correcting setTimeout targeting each next phone-send
  // boundary (see msUntilNextPollBoundary) rather than a fixed-period setInterval, so it stays
  // aligned to :00/:15/:30/:45 instead of drifting to whatever arbitrary phase this effect
  // happened to first run at.
  useEffect(() => {
    if (!active || !liveUrl || scrubTimeMs !== null || !pageVisible) return
    let cancelled = false
    let stopped = false
    let timerId: ReturnType<typeof setTimeout> | undefined

    async function fetchAndUpdate() {
      try {
        const res = await fetch(liveUrl!, { headers })
        if (cancelled) return
        if (!res.ok) {
          setError(livePollingError(res.status))
          if (res.status === 404) {
            stopped = true
            setInvalidInvite(true)
          }
          // A race's join code never gets positions, so asking again is pointless.
          if (res.status === 403) stopped = true
          return
        }
        const runnerGroups: RunnerPosition[][] = await res.json()
        if (cancelled) return
        setError(null)
        const updates = runnerGroups.flat()
        logNewPositions(updates)
        setByRunner(prev => mergeIntoByRunner(prev, updates))
      } catch {
        if (!cancelled) setError('Network error while loading live positions.')
      }
    }

    function scheduleNext() {
      if (cancelled || stopped) return
      timerId = setTimeout(async () => {
        await fetchAndUpdate()
        scheduleNext()
      }, msUntilNextPollBoundary(Date.now()))
    }

    fetchAndUpdate().then(scheduleNext)
    return () => {
      cancelled = true
      clearTimeout(timerId)
    }
  }, [active, liveUrl, scrubTimeMs, pageVisible]) // eslint-disable-line react-hooks/exhaustive-deps

  function fetchWindow(sinceMs: number, untilMs: number) {
    if (!recordingBase) return
    const key = `${sinceMs}:${untilMs}`
    if (inFlightRef.current.has(key)) return
    inFlightRef.current.add(key)
    setLoading(true)

    const since = new Date(sinceMs).toISOString()
    const until = new Date(untilMs).toISOString()

    fetch(`${recordingBase}/recording?since=${encodeURIComponent(since)}&until=${encodeURIComponent(until)}`, {
      headers,
    })
      .then(async res => {
        if (!res.ok) throw new Error(`Failed to load recording window: HTTP ${res.status}`)
        const text = await res.text()
        const updates = parseNdjson(text)
        logNewPositions(updates)
        setByRunner(prev => mergeIntoByRunner(prev, updates))
        setFetchedRanges(prev => mergeRange(prev, { since: sinceMs, until: untilMs }))
      })
      .catch(err => console.error('[useSessionTimeline] window fetch failed', err))
      .finally(() => {
        inFlightRef.current.delete(key)
        setLoading(false)
      })
  }

  function ensureCovered(targetMs: number) {
    const floor = effectiveRunStartMs ?? targetMs
    const since = Math.max(floor, targetMs - WINDOW_MS)
    if (isRangeCovered(fetchedRangesRef.current, since, targetMs)) return
    fetchWindow(since, targetMs)
  }

  // Drag handling: dragTo just moves the (frozen) preview position; the actual fetch is
  // deferred until DRAG_SETTLE_MS after the user stops dragging, per product decision to pause
  // rather than fetch continuously mid-drag.
  function dragTo(ms: number) {
    if (playingRef.current) { playingRef.current = false; setPlaying(false) }
    if (settleTimerRef.current) clearTimeout(settleTimerRef.current)
    setScrubTimeMs(Math.max(effectiveRunStartMs ?? ms, Math.min(ms, nowMs)))
  }

  function dragEnd() {
    if (settleTimerRef.current) clearTimeout(settleTimerRef.current)
    settleTimerRef.current = setTimeout(() => {
      setScrubTimeMs(current => {
        if (current !== null) ensureCovered(current)
        return current
      })
    }, DRAG_SETTLE_MS)
  }

  function goLive() {
    if (settleTimerRef.current) clearTimeout(settleTimerRef.current)
    playingRef.current = false
    setPlaying(false)
    setScrubTimeMs(null)
  }

  // Starting cold (never scrubbed) defaults to the beginning of the run, the same as any video
  // player starting playback with no prior seek — without this, pressing Play before ever
  // touching the scrubber silently did nothing, since there was no "here" to play from yet.
  function play() {
    const startAt = scrubTimeMs ?? effectiveRunStartMs
    if (startAt === null) return
    if (scrubTimeMs === null) {
      ensureCovered(startAt)
      setScrubTimeMs(startAt)
    }
    playingRef.current = true
    setPlaying(true)
  }

  function pause() {
    playingRef.current = false
    setPlaying(false)
  }

  // Fetches (sinceMs, untilMs] forward of the playhead and returns what came back, merging it into
  // the cache. Unlike fetchWindow it hands the rows back directly: skipToNextPosition needs them
  // immediately, and state updates from setByRunner aren't visible until the next render.
  async function fetchForwardWindow(sinceMs: number, untilMs: number): Promise<RunnerPosition[]> {
    if (!recordingBase) return []
    const since = new Date(sinceMs).toISOString()
    const until = new Date(untilMs).toISOString()
    const res = await fetch(`${recordingBase}/recording?since=${encodeURIComponent(since)}&until=${encodeURIComponent(until)}`, {
      headers,
    })
    if (!res.ok) throw new Error(`Failed to load recording window: HTTP ${res.status}`)
    const updates = parseNdjson(await res.text())
    logNewPositions(updates)
    setByRunner(prev => mergeIntoByRunner(prev, updates))
    // A truncated response only covers part of the range, so it must not be recorded as fetched.
    if (res.headers.get('X-Truncated') !== 'true') {
      setFetchedRanges(prev => mergeRange(prev, { since: sinceMs, until: untilMs }))
    }
    return updates
  }

  // Jumps the playhead to the next position anyone reported after the current one — in practice,
  // over a stretch where nobody was updating (out of coverage, etc). The next position may not be
  // loaded (replay only caches windows around where you've scrubbed), so this searches forward in
  // SKIP_LOOKAHEAD_MS steps, fetching each step, until it finds one or reaches the end of the run.
  async function skipToNextPosition() {
    const from = scrubTimeMs
    const end = lastActivityMs
    if (from === null || end === null || from >= end || skippingRef.current) return
    skippingRef.current = true
    setSkipping(true)
    try {
      const fetched: RunnerPosition[] = []
      let searchedTo = from
      while (searchedTo < end) {
        const windowStart = searchedTo
        searchedTo = Math.min(searchedTo + SKIP_LOOKAHEAD_MS, end)
        if (!isRangeCovered(fetchedRangesRef.current, windowStart + 1, searchedTo)) {
          fetched.push(...await fetchForwardWindow(windowStart + 1, searchedTo))
        }
        const next = nextPositionAfterMs(
          mergeIntoByRunner(byRunnerRef.current, fetched),
          from,
        )
        if (next !== null && next <= searchedTo) {
          ensureCovered(next)
          setScrubTimeMs(next)
          return
        }
      }
    } catch (err) {
      console.error('[useSessionTimeline] skip failed', err)
    } finally {
      skippingRef.current = false
      setSkipping(false)
    }
  }

  // The mirror of skipToNextPosition: steps back to the latest position anyone reported before the
  // playhead, searching backward in SKIP_LOOKAHEAD_MS steps down to the run start. The search starts
  // no later than just past the last known position (so following, or a playhead parked after the
  // run ended, steps straight onto the last position instead of sweeping empty windows back from
  // now). A cached candidate is only trusted once everything between it and the playhead is loaded,
  // so a closer position in an unfetched gap can't be stepped over.
  async function skipToPreviousPosition() {
    const floor = effectiveRunStartMs
    if (floor === null || lastActivityMs === null || skippingRef.current) return
    const from = Math.min(scrubTimeMs ?? Infinity, lastActivityMs + 1)
    if (from <= floor) return
    skippingRef.current = true
    setSkipping(true)
    try {
      const fetched: RunnerPosition[] = []
      let searchedFrom = from
      for (;;) {
        const previous = previousPositionBeforeMs(mergeIntoByRunner(byRunnerRef.current, fetched), from)
        if (previous !== null && (previous >= searchedFrom || isRangeCovered(fetchedRangesRef.current, previous, from))) {
          ensureCovered(previous)
          setScrubTimeMs(previous)
          return
        }
        if (searchedFrom <= floor) return
        const windowEnd = searchedFrom
        searchedFrom = Math.max(searchedFrom - SKIP_LOOKAHEAD_MS, floor)
        if (!isRangeCovered(fetchedRangesRef.current, searchedFrom, windowEnd - 1)) {
          fetched.push(...await fetchForwardWindow(searchedFrom, windowEnd - 1))
        }
      }
    } catch (err) {
      console.error('[useSessionTimeline] skip back failed', err)
    } finally {
      skippingRef.current = false
      setSkipping(false)
    }
  }

  // Virtual clock driving playback once scrubbed. Rejoins live when it catches up to "now".
  // Also pauses (without touching `playing`/`scrubTimeMs`) while the page is hidden, so a
  // backgrounded replay doesn't keep ticking and issuing window fetches unseen — it resumes
  // from exactly where it left off once the page is visible again.
  useEffect(() => {
    if (!playing || !pageVisible) return
    playingRef.current = true
    const id = setInterval(() => {
      if (!playingRef.current) return
      setScrubTimeMs(t => {
        if (t === null) return t
        const next = t + TICK_MS * speedRef.current
        if (next >= nowMs) {
          playingRef.current = false
          setPlaying(false)
          return null // caught up to live — rejoin live-follow
        }
        ensureCovered(next)
        return next
      })
    }, TICK_MS)
    return () => { playingRef.current = false; clearInterval(id) }
  }, [playing, nowMs, pageVisible]) // eslint-disable-line react-hooks/exhaustive-deps

  // The playhead time: wall-clock while following live, the scrub position while replaying.
  const virtualNowMs = scrubTimeMs ?? nowMs

  const positions = useMemo((): RunnerPosition[][] | undefined => {
    const result = positionsAtCutoff(byRunner, virtualNowMs)
    return result.length > 0 ? result : undefined
  }, [byRunner, virtualNowMs])

  const allPositions = useMemo(() => [...byRunner.values()].flat(), [byRunner])

  const polledLatestMs = useMemo(() => latestActivityMs(byRunner), [byRunner])
  const lastActivityMs = useMemo(() => maxOrNull(polledLatestMs, metaLatestMs), [polledLatestMs, metaLatestMs])
  const isLive = useMemo(
    () => liveUrl !== null && isSessionLive(lastActivityMs, nowMs, LIVE_STALE_MS),
    [liveUrl, lastActivityMs, nowMs],
  )

  // A finished session's resting view defaults to its start rather than "now" (scrubTimeMs stays
  // null until this fires) — otherwise the scrubber reads as sitting at the end, since "now" for
  // a recording from weeks ago is well past every real position. A still-live session skips this
  // and stays in follow mode instead, tracking the actual live position as it arrives.
  useEffect(() => {
    // A live-only view has no past to rest on, so it always follows.
    if (!active || !recordingBase || scrubTimeMs !== null || isLive || effectiveRunStartMs === null) return
    ensureCovered(effectiveRunStartMs)
    setScrubTimeMs(effectiveRunStartMs)
  }, [active, recordingBase, scrubTimeMs, isLive, effectiveRunStartMs]) // eslint-disable-line react-hooks/exhaustive-deps

  // Flags runners whose device can't currently determine a heading — CoreLocation reports
  // heading as null when its course confidence is too low, which tends to coincide with the
  // position itself being untrustworthy (confirmed against a real session: the runner's dot
  // was visibly in the wrong place with no direction arrow at the same time). Not a Dot Watcher
  // bug, but worth telling viewers about so a wrong/frozen-looking dot doesn't look like the app
  // lost the plot. Stays flagged per-runner until GPS_JUMP_CLEAR_STREAK consecutive readings
  // with a real heading follow (see findGpsSignalLoss), not just the next single good one.
  const runnersWithGpsSignalLoss = useMemo(() => findGpsSignalLoss(byRunner), [byRunner])

  // Runners with a genuine mid-track gap right at the current playhead — see findRunnersWithGap
  // for why this is distinct from "hasn't reported yet" (already omitted from `positions`) and
  // from GPS signal loss (which is heading-quality based, not a data-gap check).
  const runnersWithGap = useMemo(() => findRunnersWithGap(byRunner, virtualNowMs), [byRunner, virtualNowMs])

  // Runners actively reporting but barely moving over the last SLEEPING_WINDOW_MS — distance
  // based, not elapsed-time based, so it never overlaps with runnersWithGap (which only fires on
  // absence of data): a runner can't be judged "not moving" from data that doesn't exist.
  const runnersSleeping = useMemo(() => findSleepingRunners(byRunner, virtualNowMs), [byRunner, virtualNowMs])

  // Live per-runner countdown to their next expected post — only for runners on a slower-than-
  // normal cadence (e.g. satellite), see findAdaptiveCountdowns. Recomputed every second via
  // virtualNowMs so it ticks down without any extra network requests, per the plan's design.
  const runnerCountdowns = useMemo(
    () => findAdaptiveCountdowns(byRunner, virtualNowMs, PHONE_SEND_INTERVAL_MS),
    [byRunner, virtualNowMs],
  )

  // When a runner is missing (see runnersWithGap above), the timestamp of their last known
  // position — lets Legend show "Last: 10:42am" instead of just "Missing location".
  const runnerLastSeenMs = useMemo(() => findLastSeenMs(byRunner, virtualNowMs), [byRunner, virtualNowMs])

  // Runners whose most recent report at the current playhead came over an OS-classified
  // ultra-constrained network path (satellite, in practice) — see findUltraConstrainedRunners for
  // why this is independent of runnerCountdowns above; a slower cadence and this flag can occur
  // separately from each other.
  const runnersUltraConstrained = useMemo(
    () => findUltraConstrainedRunners(byRunner, virtualNowMs),
    [byRunner, virtualNowMs],
  )

  // Runners whose most recent report at the current playhead is at or below one of the two
  // battery thresholds — see findRunnersWithLowBattery. Independent of every other status here,
  // same reasoning as runnersUltraConstrained above.
  const runnerBatteryStatus = useMemo(
    () => findRunnersWithLowBattery(byRunner, virtualNowMs),
    [byRunner, virtualNowMs],
  )

  return {
    positions,
    allPositions,
    following: scrubTimeMs === null,
    scrubTimeMs,
    runStartMs: effectiveRunStartMs,
    nowMs,
    virtualNowMs,
    isLive,
    lastActivityMs,
    pollIntervalMs: PHONE_SEND_INTERVAL_MS,
    runnersWithGpsSignalLoss,
    runnersWithGap,
    runnersSleeping,
    runnersUltraConstrained,
    runnerBatteryStatus,
    runnerCountdowns,
    runnerLastSeenMs,
    playing,
    speed,
    loading,
    error,
    invalidInvite,
    canSkip: scrubTimeMs !== null && lastActivityMs !== null && scrubTimeMs < lastActivityMs,
    skipping,
    skipToNextPosition: () => void skipToNextPosition(),
    skipToPreviousPosition: () => void skipToPreviousPosition(),
    dragTo,
    dragEnd,
    goLive,
    play,
    pause,
    setSpeed,
  }
}
