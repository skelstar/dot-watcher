import { useEffect, useRef, useState, type RefObject } from 'react'
import { createRoot, type Root } from 'react-dom/client'
import { createElement } from 'react'
// maplibre-gl has no default export (unlike mapbox-gl) — named imports only.
import { MapLibreMap, Marker, LngLat, LngLatBounds, type AnimationOptions } from 'maplibre-gl'
import type { RunnerPosition } from './types.ts'
import Arrow, { ARROW_SIZE } from './components/Arrow.tsx'
import Dot from './components/Dot.tsx'
import RaceTag from './components/RaceTag.tsx'
import { ALONE, tagOffsets, type ScreenPoint } from './raceTags.ts'

/** A dot with no name (a group's No names rule): grey, as the phones draw a stranger nearby. */
const NO_NAME_GREY = '#9EA3A8'

interface MarkerEntry {
  marker: Marker
  root: Root
  isLatest: boolean
}

interface RunnerMarkersResult {
  visibleRunners: string[]
  offScreenRunners: string[]
  allRunners: string[]
  followedRunner: string | null
  followingAll: boolean
  centerOnRunner: (name: string) => void
  followRunner: (name: string) => void
  unfollowRunner: () => void
  fitAll: () => void
}

export function useRunnerMarkers(
  mapRef: RefObject<MapLibreMap | null>,
  positions: RunnerPosition[][] | undefined,
  nowMs: number,
  runnersWithGpsSignalLoss: Set<string> = new Set(),
  runnersWithGap: Set<string> = new Set(),
  runnersSleeping: Set<string> = new Set(),
  runnersUltraConstrained: Set<string> = new Set(),
  /** A runner to follow once they appear (a shared race link's `?follow=214`), matched by name or race number. */
  followOnLoad?: string | null,
): RunnerMarkersResult {
  const markersRef = useRef<Record<string, MarkerEntry>>({})
  const latestPositionsRef = useRef<Record<string, [number, number]>>({})
  const latestMarkerRef = useRef<Record<string, {
    root: Root
    heading: number | null
    colour: string
    timestamp: string
    // A group shown by number: drawn as a race-number tag. noName: a dot with no name (No names).
    raceNumber?: string | null
    noName?: boolean
  }>>({})
  const pendingFollowRef = useRef<string | null>(followOnLoad?.trim().toUpperCase() || null)
  const virtualNowRef = useRef<number | null>(null)
  const signalLossRef = useRef<Set<string>>(runnersWithGpsSignalLoss)
  signalLossRef.current = runnersWithGpsSignalLoss
  const gapRef = useRef<Set<string>>(runnersWithGap)
  gapRef.current = runnersWithGap
  const sleepingRef = useRef<Set<string>>(runnersSleeping)
  sleepingRef.current = runnersSleeping
  const satelliteRef = useRef<Set<string>>(runnersUltraConstrained)
  satelliteRef.current = runnersUltraConstrained
  const pendingUnmountsRef = useRef<Root[]>([])
  const [visibleRunners, setVisibleRunners] = useState<string[]>([])
  const [offScreenRunners, setOffScreenRunners] = useState<string[]>([])
  const [allRunners, setAllRunners] = useState<string[]>([])
  const [followedRunner, setFollowedRunner] = useState<string | null>(null)
  const followedRunnerRef = useRef<string | null>(null)
  // Defaults to true (rather than requiring a click on "Fit all") so the camera tracks whoever's
  // on screen from the very first frame - a cold reload of a finished session used to leave the
  // map wherever it was initialized (Wellington) until the viewer found and clicked that button.
  const [followingAll, setFollowingAll] = useState(true)
  const followingAllRef = useRef(true)
  const dragListenerMapRef = useRef<MapLibreMap | null>(null)

  // Unmounting a React root synchronously while another root's render is still being committed
  // (e.g. recluster() rendering into a sibling marker in the same tick) trips React's reentrancy
  // guard ("Attempted to synchronously unmount a root while React was already rendering"). Roots
  // queued here are dropped for good — nothing else may hold or render into them — so it's safe
  // to defer their unmount, but deferring only to "the next applyPositions call" isn't enough:
  // ticks can arrive faster than a render commits (e.g. rapid live-polling or scrub playback),
  // so the very next call can still land mid-commit. queueMicrotask runs after the current
  // synchronous call stack (and its render) finishes, so the unmount is guaranteed to land
  // outside any in-flight render.
  function flushPendingUnmounts() {
    if (pendingUnmountsRef.current.length === 0) return
    const roots = pendingUnmountsRef.current
    pendingUnmountsRef.current = []
    queueMicrotask(() => {
      for (const root of roots) root.unmount()
    })
  }

  function applyPositions(runnerGroups: RunnerPosition[][], map: MapLibreMap, virtualNow?: number) {
    if (dragListenerMapRef.current !== map) {
      dragListenerMapRef.current = map
      // The map library's own movestart/zoomstart events are unreliable here: their originalEvent is only
      // set for some gesture sources (e.g. a real click on the zoom button) and not others (wheel
      // and ctrl-wheel/trackpad-pinch zoom fire with originalEvent undefined, indistinguishable
      // from our own programmatic easeTo()/fitBounds() calls below). Listening on the raw DOM
      // events instead catches genuine user input at the source, unaffected by that inconsistency.
      const onUserGesture = () => {
        unfollowRunner()
        unfollowAll()
      }
      const container = map.getCanvasContainer()
      container.addEventListener('mousedown', onUserGesture)
      container.addEventListener('touchstart', onUserGesture)
      container.addEventListener('wheel', onUserGesture)
      // The zoom +/- buttons (NavigationControl) live outside the canvas container, so they
      // don't reach the listeners above — but a real click on them does carry originalEvent.
      map.on('zoomstart', (e) => { if (e.originalEvent) onUserGesture() })
    }
    flushPendingUnmounts()
    if (virtualNow !== undefined) virtualNowRef.current = virtualNow
    const seen = new Set<string>()

    for (const positions of runnerGroups) {
      if (!positions.length) continue
      const lastIndex = positions.length - 1

      positions.forEach((pos, i) => {
        const { runnerName, latitude, longitude, heading } = pos
        const key = `${runnerName}:${pos.timestamp}`
        const isLatest = i === lastIndex
        seen.add(key)

        const lngLat: [number, number] = [longitude, latitude]
        const colour = runnerColour(runnerName)

        const existing = markersRef.current[key]
        if (existing && existing.isLatest === isLatest) {
          existing.marker.setLngLat(lngLat)
          if (isLatest) {
            latestMarkerRef.current[runnerName] = {
              root: existing.root, heading, colour, timestamp: pos.timestamp, raceNumber: pos.raceNumber, noName: pos.noName,
            }
          }
        } else {
          if (existing) {
            existing.marker.remove()
            delete markersRef.current[key]
            // Dropping a marker whose root is still the one referenced by latestMarkerRef (e.g.
            // rapid scrubbing that revisits a timestamp before the previous unmount could run)
            // would leave recluster() rendering into an unmounted root, so only queue unmount
            // once nothing else can still reference it. The unmount itself is deferred to the
            // next applyPositions call so it never races a same-tick render (see flushPendingUnmounts).
            const stillReferenced = Object.values(markersRef.current).some(e => e.root === existing.root)
              || Object.values(latestMarkerRef.current).some(m => m.root === existing.root)
            if (!stillReferenced) pendingUnmountsRef.current.push(existing.root)
          }

          const el = document.createElement('div')
          const root = createRoot(el)
          if (isLatest) {
            latestMarkerRef.current[runnerName] = {
              root, heading, colour, timestamp: pos.timestamp, raceNumber: pos.raceNumber, noName: pos.noName,
            }
          } else {
            root.render(createElement(Dot, { colour }))
          }
          const marker = new Marker({ element: el, offset: [0, 0] })
            .setLngLat(lngLat)
            .addTo(map)
          markersRef.current[key] = { marker, root, isLatest }
        }
      })
    }

    for (const key of Object.keys(markersRef.current)) {
      if (!seen.has(key)) {
        const stale = markersRef.current[key]
        stale.marker.remove()
        delete markersRef.current[key]
        // See comment above: only queue unmount once no other entry still points at this root.
        const stillReferenced = Object.values(markersRef.current).some(e => e.root === stale.root)
          || Object.values(latestMarkerRef.current).some(m => m.root === stale.root)
        if (!stillReferenced) pendingUnmountsRef.current.push(stale.root)
      }
    }

    for (const positions of runnerGroups) {
      if (!positions.length) continue
      const latest = positions[positions.length - 1]
      latestPositionsRef.current[latest.runnerName] = [latest.longitude, latest.latitude]
    }
    updateVisibleRunners(map)
    recluster(map)

    // A shared race link opens on that runner once they're on the map.
    const pending = pendingFollowRef.current
    if (pending) {
      const match = Object.entries(latestMarkerRef.current).find(([name, info]) =>
        name.toUpperCase() === pending || info.raceNumber?.toUpperCase() === pending)
      if (match) {
        pendingFollowRef.current = null
        followRunner(match[0])
      }
    }

    const followed = followedRunnerRef.current
    if (followed) {
      const pos = latestPositionsRef.current[followed]
      if (pos) map.easeTo({ center: pos, duration: 300 })
    } else if (followingAllRef.current) {
      fitAllBounds(map, { duration: 300 })
    }
  }

  // Renders whenever the timeline hook produces a new frame — whether from live polling or
  // from a scrubbed/replayed position.
  useEffect(() => {
    if (positions === undefined) return
    const map = mapRef.current
    if (!map) return
    applyPositions(positions, map, nowMs)
  }, [positions, nowMs]) // eslint-disable-line react-hooks/exhaustive-deps

  function recluster(map: MapLibreMap) {
    const all = Object.entries(latestPositionsRef.current)
    if (all.length === 0) return
    // Race-number tags and nameless dots have their own layout (raceTags.ts); the rest share labels as before.
    const isTagged = (name: string) => {
      const info = latestMarkerRef.current[name]
      return !!info && (!!info.raceNumber || !!info.noName)
    }
    const runners = all.filter(([name]) => !isTagged(name))
    const tagged = all.filter(([name]) => isTagged(name))
    const offsets = tagOffsets(new Map<string, ScreenPoint>(
      tagged
        .filter(([name]) => !!latestMarkerRef.current[name]?.raceNumber)
        .map(([name, lngLat]) => {
          const p = map.project(new LngLat(lngLat[0], lngLat[1]))
          return [name, { x: p.x, y: p.y }]
        }),
    ))

    const THRESHOLD_PX = 60
    const assigned = new Set<string>()
    const labels = new Map<string, string>()

    for (const [name, lngLat] of runners) {
      if (assigned.has(name)) continue
      const p = map.project(new LngLat(lngLat[0], lngLat[1]))
      const cluster = [name]
      assigned.add(name)

      for (const [otherName, otherLngLat] of runners) {
        if (assigned.has(otherName)) continue
        const q = map.project(new LngLat(otherLngLat[0], otherLngLat[1]))
        if (Math.hypot(q.x - p.x, q.y - p.y) <= THRESHOLD_PX) {
          cluster.push(otherName)
          assigned.add(otherName)
        }
      }

      labels.set(cluster[0], cluster.join(', '))
      for (let i = 1; i < cluster.length; i++) labels.set(cluster[i], '')
    }

    const stationaryRunners = new Set<string>()

    // These four states are each judged from their own independent signal (data gap, distance
    // moved, heading quality) rather than derived from one another, so a runner is exactly one
    // of missing/stationary/normal — signalLoss is a separate overlay that can combine with any
    // of them (see Arrow.tsx).
    for (const [name, info] of Object.entries(latestMarkerRef.current)) {
      if (info.raceNumber || info.noName) {
        const stale = gapRef.current.has(name) || sleepingRef.current.has(name)
        info.root.render(createElement(RaceTag, {
          number: info.raceNumber || null,
          colour: info.noName ? NO_NAME_GREY : info.colour,
          offset: offsets.get(name) ?? ALONE,
          stale,
          onClick: () => followRunner(name),
        }))
        continue
      }
      const label = labels.get(name) ?? name
      const missing = gapRef.current.has(name)
      const stationary = !missing && sleepingRef.current.has(name)
      if (stationary) stationaryRunners.add(name)
      info.root.render(createElement(Arrow, {
        name,
        heading: info.heading,
        colour: info.colour,
        label,
        stationary,
        missing,
        signalLoss: signalLossRef.current.has(name),
        satellite: satelliteRef.current.has(name),
        onClick: () => followRunner(name),
      }))
    }

    for (const [key, entry] of Object.entries(markersRef.current)) {
      if (entry.isLatest) continue
      const runnerName = key.substring(0, key.indexOf(':'))
      entry.root.render(createElement(Dot, { colour: runnerColour(runnerName), hidden: stationaryRunners.has(runnerName) }))
    }
  }

  function updateVisibleRunners(map: MapLibreMap) {
    const all = Object.entries(latestPositionsRef.current)
    const visible = all.filter(([, pos]) => isInView(map, pos)).map(([name]) => name)
    const offScreen = all.filter(([, pos]) => !isInView(map, pos)).map(([name]) => name)
    const everyone = all.map(([name]) => name).sort((a, b) => a.localeCompare(b))
    setVisibleRunners(prev =>
      prev.length === visible.length && prev.every((r, i) => r === visible[i]) ? prev : visible
    )
    setOffScreenRunners(prev =>
      prev.length === offScreen.length && prev.every((r, i) => r === offScreen[i]) ? prev : offScreen
    )
    setAllRunners(prev =>
      prev.length === everyone.length && prev.every((r, i) => r === everyone[i]) ? prev : everyone
    )
  }

  useEffect(() => {
    const map = mapRef.current
    if (!map) return
    const onMove = () => updateVisibleRunners(map)
    const onMoveEnd = () => recluster(map)
    map.on('move', onMove)
    map.on('moveend', onMoveEnd)
    return () => {
      map.off('move', onMove)
      map.off('moveend', onMoveEnd)
    }
  }, [mapRef.current]) // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    return () => {
      for (const { marker, root } of Object.values(markersRef.current)) {
        marker.remove()
        root.unmount()
      }
      markersRef.current = {}
      flushPendingUnmounts()
    }
  }, [])

  function centerOnRunner(name: string) {
    const pos = latestPositionsRef.current[name]
    const map = mapRef.current
    if (!pos || !map) return
    map.easeTo({ center: pos, zoom: Math.max(map.getZoom(), 15) })
  }

  function followRunner(name: string) {
    unfollowAll()
    followedRunnerRef.current = name
    setFollowedRunner(name)
    const pos = latestPositionsRef.current[name]
    const map = mapRef.current
    if (pos && map) map.easeTo({ center: pos })
  }

  function unfollowRunner() {
    if (!followedRunnerRef.current) return
    followedRunnerRef.current = null
    setFollowedRunner(null)
  }

  function unfollowAll() {
    if (!followingAllRef.current) return
    followingAllRef.current = false
    setFollowingAll(false)
  }

  function fitAllBounds(map: MapLibreMap, options?: AnimationOptions) {
    const coords = Object.values(latestPositionsRef.current)
    if (coords.length === 0) return
    if (coords.length === 1) {
      map.easeTo({ center: coords[0], zoom: 15, ...options })
    } else {
      const bounds = coords.reduce(
        (b, c) => b.extend(c),
        new LngLatBounds(coords[0], coords[0]),
      )
      map.fitBounds(bounds, { padding: 80, maxZoom: 16, ...options })
    }
  }

  function fitAll() {
    unfollowRunner()
    followingAllRef.current = true
    setFollowingAll(true)
    const map = mapRef.current
    if (map) fitAllBounds(map)
  }

  return { visibleRunners, offScreenRunners, allRunners, followedRunner, followingAll, centerOnRunner, followRunner, unfollowRunner, fitAll }
}

export { ARROW_SIZE }

const COLOUR_PALETTE = [
  '#dc2626', // red
  '#0891b2', // teal
  '#d97706', // amber
  '#7c3aed', // violet
  '#16a34a', // green
  '#db2777', // pink
  '#2563eb', // blue
  '#65a30d', // lime
]

function isInView(map: MapLibreMap, [lng, lat]: [number, number]): boolean {
  const { offsetWidth, offsetHeight } = map.getContainer()
  const pad = 80
  const p = map.project(new LngLat(lng, lat))
  return p.x >= -pad && p.y >= -pad && p.x <= offsetWidth + pad && p.y <= offsetHeight + pad
}

function nameHash(name: string): number {
  let h = 0
  for (const c of name) h = (h * 31 + c.charCodeAt(0)) >>> 0
  return h
}

export function runnerColour(name: string): string {
  return COLOUR_PALETTE[nameHash(name) % COLOUR_PALETTE.length]
}
