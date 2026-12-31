import { useEffect, useRef, useState, type CSSProperties } from 'react'
import { MapLibreMap, Marker, NavigationControl } from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { MAP_STYLES, DEFAULT_MAP_STYLE_ID, LINZ_ATTRIBUTION, LEGAL_LINKS_ATTRIBUTION, type MapStyleId } from './map/mapStyle.ts'
import MapStyleToggle from './MapStyleToggle.tsx'
import Terrain3DToggle from './Terrain3DToggle.tsx'
import AccountButton from './AccountButton.tsx'
import SignInPanel from './SignInPanel.tsx'
import { useAuthSession } from './useAuthSession.ts'
import { useTerrain3d, TERRAIN_MAX_PITCH } from './useTerrain3d.ts'
import { page, card, icon, headline, body } from './cardPageStyles.ts'
import { initialsFor } from './components/InitialsBadge.tsx'
import { clockText, nextUpdateFraction, statusLine, watchState, type WatchViewDto } from './watchView.ts'
import { useRouteLayer } from './useRouteLayer.ts'
import { useWaypointLayer } from './useWaypointLayer.ts'
import { parseGpxCoordinates, parseGpxWaypoints, type GpxWaypoint } from './gpx.ts'
import { apiHeaders } from './apiHeaders.ts'

interface Props {
  serverUrl: string
  token: string
}

const POLL_MS = 10_000
// A trip link between runs: nothing is moving, so ask less often.
const POLL_NOT_OUT_MS = 60_000

type Load = { kind: 'loading' } | { kind: 'notFound' } | { kind: 'ok'; view: WatchViewDto; loadedAtMs: number }

// Shown at /watch/{token}: one casual runner on a map, for someone who was sent the link. A trip link stays the
// same from run to run and shows a card between them (.ai/plans/trip-links.md). No sign-in and
// no app. The secret in the address is the whole credential, so the page keeps it out of referrers and
// search indexes. The server answers only with that runner's position (see WatchController).
export default function WatchPage({ serverUrl, token }: Props) {
  const containerRef = useRef<HTMLDivElement>(null)
  const mapRef = useRef<MapLibreMap | null>(null)
  const markerRef = useRef<{ marker: Marker; ring: HTMLElement; arrow: HTMLElement; badge: HTMLElement } | null>(null)
  const followingRef = useRef(true)
  const [load, setLoad] = useState<Load>({ kind: 'loading' })
  const [following, setFollowing] = useState(true)
  const [offline, setOffline] = useState(false)
  // A browser with no WebGL can't draw the map; the page then falls back to the position as text.
  const [mapFailed, setMapFailed] = useState(false)
  const [nowMs, setNowMs] = useState(Date.now())
  const [mapStyleId, setMapStyleId] = useState<MapStyleId>(DEFAULT_MAP_STYLE_ID)
  // Optional sign-in, as on the session map. It changes nothing on this page: the link is the whole
  // credential, and a signed-in viewer sees the same initials as anyone else.
  const authSession = useAuthSession()
  const [accountOpen, setAccountOpen] = useState(false)
  const { enabled: terrainOn, toggle: toggleTerrain, attach: attachTerrain } = useTerrain3d(mapRef)

  // Keeps the link out of search results and out of the Referer header sent to other sites.
  useEffect(() => {
    const robots = document.createElement('meta')
    robots.name = 'robots'
    robots.content = 'noindex'
    const referrer = document.createElement('meta')
    referrer.name = 'referrer'
    referrer.content = 'no-referrer'
    document.head.append(robots, referrer)
    return () => { robots.remove(); referrer.remove() }
  }, [])

  // Poll while the page is visible; a failed poll keeps the last answer on screen. The server only hears
  // from a viewer while the tab is on screen, which is how the runner's Activity tab knows how long it
  // was watched (server: WatchViewingTracker).
  useEffect(() => {
    let cancelled = false
    let stopped = false
    let inFlight = false
    let pollMs = POLL_MS
    let timer: number | undefined

    async function poll() {
      if (document.visibilityState === 'hidden') { schedule(); return }
      inFlight = true
      try {
        // No sign-in (null), but the browser id, so the runner's activity can tell viewers apart.
        const response = await fetch(`${serverUrl}/watch/${encodeURIComponent(token)}`, {
          cache: 'no-store',
          headers: apiHeaders(null, 'web-watch'),
        })
        if (cancelled) return
        if (response.status === 404) {
          setLoad({ kind: 'notFound' })
          stopped = true
          return // a link that doesn't exist won't start to; stop asking
        }
        if (response.ok) {
          const next = (await response.json()) as WatchViewDto
          if (cancelled) return
          pollMs = watchState(next, Date.now()).kind === 'notOut' ? POLL_NOT_OUT_MS : POLL_MS
          setLoad({ kind: 'ok', view: next, loadedAtMs: Date.now() })
          setOffline(false)
        } else {
          setOffline(true)
        }
      } catch {
        if (!cancelled) setOffline(true)
      } finally {
        inFlight = false
      }
      schedule()
    }

    function schedule() {
      if (!cancelled) timer = window.setTimeout(poll, pollMs)
    }

    // Back on screen: ask now rather than at the next tick, so the map is current at once.
    function onVisibilityChange() {
      if (document.visibilityState !== 'visible' || cancelled || stopped || inFlight) return
      window.clearTimeout(timer)
      void poll()
    }

    document.addEventListener('visibilitychange', onVisibilityChange)
    void poll()
    return () => {
      cancelled = true
      window.clearTimeout(timer)
      document.removeEventListener('visibilitychange', onVisibilityChange)
    }
  }, [serverUrl, token])

  // Once a second, so "updated 12 s ago" keeps counting between polls.
  useEffect(() => {
    const id = window.setInterval(() => setNowMs(Date.now()), 1000)
    return () => window.clearInterval(id)
  }, [])

  const view = load.kind === 'ok' ? load.view : null
  const hasMap = load.kind !== 'notFound'

  // The runner's GPX route, fetched when the poll says they have one and dropped when they remove it.
  const [routeCoordinates, setRouteCoordinates] = useState<[number, number][] | null>(null)
  const [waypoints, setWaypoints] = useState<GpxWaypoint[] | null>(null)
  const hasRoute = view?.hasRoute === true && !view.ended
  // A tab hidden overnight can go from one run to the next without seeing the gap, so a new run fetches again.
  const runStartedAt = view?.trip?.runStartedAt ?? null
  useEffect(() => {
    if (!hasRoute) { setRouteCoordinates(null); setWaypoints(null); return }
    let cancelled = false
    void (async () => {
      try {
        const response = await fetch(`${serverUrl}/watch/${encodeURIComponent(token)}/route`, { cache: 'no-store' })
        if (!response.ok || cancelled) return
        const gpx = await response.text()
        const coordinates = parseGpxCoordinates(gpx)
        if (cancelled) return
        setRouteCoordinates(coordinates.length > 1 ? coordinates : null)
        setWaypoints(coordinates.length > 1 ? parseGpxWaypoints(gpx) : null)
      } catch {
        // A route that won't load leaves the map as it was; the runner's dot is what matters.
      }
    })()
    return () => { cancelled = true }
  }, [serverUrl, token, hasRoute, runStartedAt])
  useRouteLayer(mapRef, routeCoordinates)
  useWaypointLayer(mapRef, waypoints)

  useEffect(() => {
    document.title = view ? `${view.label} on Dot Watcher` : 'Dot Watcher'
  }, [view?.label])

  // The map exists once there is something to show it for (not for an unknown link).
  useEffect(() => {
    if (!hasMap || !containerRef.current) return
    let map: MapLibreMap
    try {
      map = new MapLibreMap({
        container: containerRef.current,
        style: MAP_STYLES[DEFAULT_MAP_STYLE_ID].url,
        center: [174.7762, -41.2865],
        zoom: 15,
        maxPitch: TERRAIN_MAX_PITCH,
        attributionControl: { compact: false, customAttribution: [LEGAL_LINKS_ATTRIBUTION, LINZ_ATTRIBUTION] },
      })
    } catch {
      setMapFailed(true)
      return
    }
    map.addControl(new NavigationControl({ showZoom: false }), 'top-right')
    attachTerrain(map)
    // Only a person's own gesture carries an originalEvent; the camera following the runner does not.
    map.on('dragstart', e => {
      if (!e.originalEvent) return
      followingRef.current = false
      setFollowing(false)
    })
    mapRef.current = map
    return () => {
      map.remove()
      mapRef.current = null
      markerRef.current = null
    }
  }, [hasMap, attachTerrain])

  // Move the runner's dot, and the camera while following.
  const position = view?.position ?? null
  useEffect(() => {
    const map = mapRef.current
    if (!map || !view) return
    if (!position) {
      // A trip link between runs, or a new run with no position yet: the last run's dot must not stay behind,
      // as it may be where the person is staying. The next run is followed from its first position.
      if (view.trip && markerRef.current) {
        markerRef.current.marker.remove()
        markerRef.current = null
        followingRef.current = true
        setFollowing(true)
      }
      return
    }
    const lngLat: [number, number] = [position.longitude, position.latitude]
    if (!markerRef.current) {
      const element = document.createElement('div')
      const ring = document.createElement('div')
      Object.assign(ring.style, ringStyle)
      const arrow = document.createElement('div')
      Object.assign(arrow.style, arrowStyle)
      const badge = document.createElement('div')
      Object.assign(badge.style, badgeStyle)
      // MapLibre positions the marker element itself (absolutely), so only its size is set here.
      element.style.width = '36px'
      element.style.height = '36px'
      element.append(ring, arrow, badge)
      markerRef.current = { marker: new Marker({ element }).setLngLat(lngLat).addTo(map), ring, arrow, badge }
      map.jumpTo({ center: lngLat })
    }
    const { marker, arrow, badge } = markerRef.current
    marker.setLngLat(lngLat)
    badge.textContent = initialsFor(view.label)
    badge.style.opacity = view.live && !view.ended ? '1' : '0.55'
    arrow.style.display = position.heading === null || !view.live ? 'none' : 'block'
    arrow.style.transform = `translate(-50%, -50%) rotate(${position.heading ?? 0}deg) translateY(-26px)`
    if (followingRef.current) map.easeTo({ center: lngLat, duration: 800 })
  }, [position?.latitude, position?.longitude, position?.heading, view?.live, view?.label, runStartedAt])

  // The dot's white border shrinks away towards the next position, as the runner's own dot does in the app.
  // With nothing to count down to, the border is whole. Runs after the effect above, which makes the marker.
  const remaining = load.kind === 'ok' ? nextUpdateFraction(load.view, load.loadedAtMs, nowMs) : null
  useEffect(() => {
    if (!markerRef.current) return
    markerRef.current.ring.style.background = ringBackground(remaining ?? 1)
  }, [remaining, position])

  // Swaps the live map's style in place; the runner's dot is a DOM marker, so it is untouched.
  function handleToggleMapStyle(next: MapStyleId) {
    setMapStyleId(next)
    mapRef.current?.setStyle(MAP_STYLES[next].url)
  }

  function recenter() {
    followingRef.current = true
    setFollowing(true)
    if (position) mapRef.current?.easeTo({ center: [position.longitude, position.latitude], duration: 600 })
  }

  if (load.kind === 'notFound') {
    return (
      <main style={page}>
        <div style={card}>
          <img src="/landing/assets/app-icon.png" alt="" style={icon} />
          <h1 style={headline}>This link isn't working</h1>
          <p style={body}>
            The run may have ended, or the link has run out or been turned off. Ask them for a new one if they are still out.
          </p>
        </div>
      </main>
    )
  }

  const state = view ? watchState(view, nowMs) : null
  // Without the map there is no ring, so the line always says when the last position came.
  const ringInterval = mapFailed ? null : view?.position?.updateIntervalSeconds ?? null
  const line = state && view ? statusLine(state, nowMs, view.position?.receivedAt ?? null, ringInterval) : 'Loading…'

  // Between a trip link's runs a card covers the map, which stays mounted underneath for the next run.
  const notOut = state?.kind === 'notOut' ? state : null
  const showControls = !mapFailed && !notOut

  return (
    <>
      {notOut && (
        <main style={{ ...page, position: 'absolute', inset: 0, zIndex: 10 }}>
          <div style={card}>
            <img src="/landing/assets/app-icon.png" alt="" style={icon} />
            <h1 style={headline}>{view?.label} isn't out right now</h1>
            {notOut.lastHeardAt && <p style={body}>Last heard from: {clockText(notOut.lastHeardAt, nowMs)}.</p>}
            <p style={{ ...body, margin: 0 }}>
              When they next go out, they'll show up here. This link works until {clockText(notOut.expiresAt, nowMs)}.
            </p>
          </div>
        </main>
      )}
      {mapFailed ? !notOut && (
        <main style={page}>
          <div style={card}>
            <img src="/landing/assets/app-icon.png" alt="" style={icon} />
            <h1 style={headline}>{view ? `Watching ${view.label}` : 'Dot Watcher'}</h1>
            <p style={body}>{line}</p>
            {position && state?.kind !== 'ended' && (
              <a
                href={`https://maps.apple.com/?ll=${position.latitude},${position.longitude}&q=${encodeURIComponent(view?.label ?? 'Runner')}`}
                rel="noopener noreferrer"
                style={{ ...body, display: 'inline-block', fontWeight: 700, color: '#1f6feb' }}
              >
                Open in Maps
              </a>
            )}
            <p style={{ ...body, fontSize: 13, margin: 0 }}>This browser can't draw the map.</p>
          </div>
        </main>
      ) : (
        <div ref={containerRef} style={{ width: '100%', height: '100%' }} />
      )}
      {showControls && <div style={bar}>
        <div style={barTitle}>{view ? `Watching ${view.label}` : 'Dot Watcher'}</div>
        <div style={{ ...chip, ...(state?.kind === 'ended' ? chipEnded : state?.kind === 'live' ? chipLive : null) }}>
          {line}
          {offline && state?.kind !== 'ended' ? ' · reconnecting…' : ''}
        </div>
      </div>}
      {showControls && <AccountButton displayName={authSession?.user.displayName ?? null} onClick={() => setAccountOpen(true)} />}
      {showControls && <MapStyleToggle styleId={mapStyleId} onToggle={handleToggleMapStyle} top={86} />}
      {showControls && <Terrain3DToggle enabled={terrainOn} onToggle={toggleTerrain} top={121} />}
      {accountOpen && <SignInPanel serverUrl={serverUrl} onClose={() => setAccountOpen(false)} />}
      {showControls && !following && position && (
        <button type="button" style={recenterButton} onClick={recenter}>Recenter</button>
      )}
    </>
  )
}

// A disc behind the badge, showing 3px all round as its border.
const ringStyle: Partial<CSSStyleDeclaration> = {
  position: 'absolute',
  inset: '-3px',
  borderRadius: '50%',
  boxShadow: '0 1px 6px rgba(0,0,0,0.35)',
}

// White for what is left of the wait, clockwise from the top; the rest is the dot's blue with a little white in it.
function ringBackground(remaining: number): string {
  if (remaining >= 1) return '#fff'
  const left = `${remaining * 360}deg`
  return `conic-gradient(#fff ${left}, #629af4 ${left})`
}

const badgeStyle: Partial<CSSStyleDeclaration> = {
  width: '36px',
  height: '36px',
  borderRadius: '50%',
  background: '#1f6feb',
  // Above the ring and arrow, which are absolutely positioned.
  position: 'relative',
  color: '#fff',
  fontFamily: 'system-ui, sans-serif',
  fontWeight: '700',
  fontSize: '14px',
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'center',
}

// A small chevron that orbits the dot to show which way the runner is heading.
const arrowStyle: Partial<CSSStyleDeclaration> = {
  position: 'absolute',
  left: '50%',
  top: '50%',
  width: '0',
  height: '0',
  borderLeft: '7px solid transparent',
  borderRight: '7px solid transparent',
  borderBottom: '12px solid #1f6feb',
  filter: 'drop-shadow(0 0 2px #fff)',
  transformOrigin: 'center',
}

const bar: CSSProperties = {
  position: 'absolute',
  top: 'max(12px, env(safe-area-inset-top))',
  left: 12,
  right: 64,
  display: 'flex',
  flexDirection: 'column',
  alignItems: 'flex-start',
  gap: 8,
  pointerEvents: 'none',
  fontFamily: '-apple-system, BlinkMacSystemFont, "SF Pro Text", system-ui, sans-serif',
}

const barTitle: CSSProperties = {
  fontSize: 20,
  fontWeight: 800,
  letterSpacing: '-0.4px',
  color: '#14151A',
  textShadow: '0 0 6px #fff, 0 0 6px #fff',
}

const chip: CSSProperties = {
  padding: '7px 14px',
  borderRadius: 999,
  background: 'rgba(255,255,255,0.9)',
  boxShadow: '0 1px 4px rgba(0,0,0,0.18)',
  fontSize: 13,
  fontWeight: 600,
  color: '#14151A',
}

const chipLive: CSSProperties = { color: '#1a7f37' }
const chipEnded: CSSProperties = { background: '#14151A', color: '#fff' }

const recenterButton: CSSProperties = {
  position: 'absolute',
  bottom: 'max(24px, env(safe-area-inset-bottom))',
  right: 16,
  padding: '12px 20px',
  border: 'none',
  borderRadius: 999,
  background: '#1f6feb',
  color: '#fff',
  fontSize: 15,
  fontWeight: 700,
  boxShadow: '0 2px 8px rgba(0,0,0,0.3)',
  cursor: 'pointer',
}
