import { useCallback, useEffect, useRef, useState, type CSSProperties } from 'react'
import { Map as MapLibreMap, LngLatBounds, Marker } from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { apiHeaders } from './apiHeaders.ts'
import { useAuthSession } from './useAuthSession.ts'
import { OSM_STYLE } from './JoinLocationPicker.tsx'
import SignInPanel from './SignInPanel.tsx'
import { stateWords, type Entrant } from './entrants.ts'
import { parseGpxCoordinates } from './gpx.ts'
import { useRouteLayer } from './useRouteLayer.ts'

interface Props {
  serverUrl: string
  inviteCode: string
}

/** What GET /group-admin/{code} sends. */
interface GroupInfo {
  sessionId: string
  name: string
  shownBy: 'initials' | 'number'
  hasRoute: boolean
}

// How often the table and map ask again while the page is open.
const POLL_MS = 15_000

/**
 * The organiser's page for one group, at /group/admin/{inviteCode} (.ai/plans/group-admin.md): sign in, then a map of
 * where runners are (labelled with their bib), a table of runners, and a GPX route. Nothing else: no registration, no
 * roster. Only the group's owner sees anything; everyone else, signed in or not, gets the same "can't see" page.
 */
export default function GroupAdminPage({ serverUrl, inviteCode }: Props) {
  const session = useAuthSession()
  const [group, setGroup] = useState<GroupInfo | null>(null)
  const [denied, setDenied] = useState(false)
  const [entrants, setEntrants] = useState<Entrant[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [signInOpen, setSignInOpen] = useState(false)
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [route, setRoute] = useState<[number, number][] | null>(null)
  const [routeBusy, setRouteBusy] = useState(false)
  const [now, setNow] = useState(() => Date.now())

  const mapRef = useRef<MapLibreMap | null>(null)
  const containerRef = useRef<HTMLDivElement>(null)
  const markersRef = useRef(new Map<string, Marker>())
  const fittedRef = useRef(false)
  const [mapReady, setMapReady] = useState(false)

  // Who is asking decides everything: look the group up whenever the sign-in changes.
  useEffect(() => {
    let cancelled = false
    setGroup(null)
    setEntrants(null)
    setDenied(false)
    if (!session) {
      setDenied(true)
      return
    }
    fetch(`${serverUrl}/group-admin/${encodeURIComponent(inviteCode)}`, { headers: apiHeaders() })
      .then(async res => {
        if (cancelled) return
        if (res.ok) setGroup(await res.json() as GroupInfo)
        else setDenied(true)
      })
      .catch(() => { if (!cancelled) setError('No connection.') })
    return () => { cancelled = true }
  }, [serverUrl, inviteCode, session?.accessToken]) // eslint-disable-line react-hooks/exhaustive-deps

  const loadEntrants = useCallback(async (sessionId: string) => {
    const res = await fetch(`${serverUrl}/sessions/${sessionId}/entrants`, { headers: apiHeaders() })
    if (!res.ok) throw new Error(`HTTP ${res.status}`)
    setEntrants(await res.json() as Entrant[])
  }, [serverUrl])

  const loadRoute = useCallback(async () => {
    const res = await fetch(`${serverUrl}/session-invites/${encodeURIComponent(inviteCode)}/route`, { headers: apiHeaders() })
    setRoute(res.ok ? parseGpxCoordinates(await res.text()) : null)
  }, [serverUrl, inviteCode])

  const sessionId = group?.sessionId
  useEffect(() => {
    if (!sessionId) return
    let cancelled = false
    async function tick() {
      try {
        await loadEntrants(sessionId!)
        if (!cancelled) setError(null)
      } catch {
        if (!cancelled) setError('Couldn’t load the runners. Will keep trying.')
      }
      if (!cancelled) setNow(Date.now())
    }
    void tick()
    void loadRoute().catch(() => undefined)
    const id = setInterval(() => { if (!document.hidden) void tick() }, POLL_MS)
    return () => { cancelled = true; clearInterval(id) }
  }, [sessionId, loadEntrants, loadRoute])

  // The map is made once the group is known, since its container only exists then.
  useEffect(() => {
    if (!group || !containerRef.current) return
    const map = new MapLibreMap({ container: containerRef.current, style: OSM_STYLE, center: [174.78, -41.29], zoom: 4 })
    mapRef.current = map
    const markers = markersRef.current
    map.once('load', () => setMapReady(true))
    return () => {
      markers.forEach(m => m.remove())
      markers.clear()
      map.remove()
      mapRef.current = null
      fittedRef.current = false
      setMapReady(false)
    }
  }, [group])

  // Route on the map; it frames the map only until runners have positions.
  const anyPosition = entrants?.some(e => e.latitude !== null) ?? false
  useRouteLayer(mapRef, mapReady ? route : null, !anyPosition)

  // One marker per runner with a position, labelled with the bib (or whoever they go by).
  useEffect(() => {
    const map = mapRef.current
    if (!map || !mapReady || !entrants) return
    const markers = markersRef.current
    const live = new Set<string>()
    const bounds = new LngLatBounds()
    for (const e of entrants) {
      if (e.latitude === null || e.longitude === null) continue
      live.add(e.userId)
      bounds.extend([e.longitude, e.latitude])
      const existing = markers.get(e.userId)
      if (existing) {
        existing.setLngLat([e.longitude, e.latitude])
        paintPin(existing.getElement(), e)
      } else {
        const el = makePin()
        paintPin(el, e)
        markers.set(e.userId, new Marker({ element: el }).setLngLat([e.longitude, e.latitude]).addTo(map))
      }
    }
    for (const [id, marker] of markers) {
      if (!live.has(id)) { marker.remove(); markers.delete(id) }
    }
    if (!fittedRef.current && live.size > 0) {
      fittedRef.current = true
      map.fitBounds(bounds, { padding: 60, maxZoom: 16, duration: 0 })
    }
  }, [entrants, mapReady])

  // Zoom the map out to show every runner who has a position.
  function showEveryone() {
    const map = mapRef.current
    if (!map || !entrants) return
    const bounds = new LngLatBounds()
    let any = false
    for (const e of entrants) {
      if (e.latitude === null || e.longitude === null) continue
      bounds.extend([e.longitude, e.latitude])
      any = true
    }
    if (any) map.fitBounds(bounds, { padding: 60, maxZoom: 16 })
  }

  // Click a runner to zoom to them; click them again to zoom back out to everyone.
  function select(entrant: Entrant) {
    if (entrant.userId === selectedId) {
      setSelectedId(null)
      showEveryone()
      return
    }
    setSelectedId(entrant.userId)
    if (entrant.latitude !== null && entrant.longitude !== null) {
      mapRef.current?.flyTo({ center: [entrant.longitude, entrant.latitude], zoom: 16 })
    }
  }

  async function pickRoute(file: File | undefined) {
    if (!file || !group) return
    setRouteBusy(true)
    setError(null)
    try {
      const gpx = await file.text()
      if (parseGpxCoordinates(gpx).length < 2) throw new Error('That file has no route in it.')
      const res = await fetch(`${serverUrl}/sessions/${group.sessionId}/route`, {
        method: 'POST',
        headers: { ...apiHeaders(), 'Content-Type': 'application/gpx+xml' },
        body: gpx,
      })
      if (!res.ok) throw new Error('Upload failed. Try again.')
      await loadRoute()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Upload failed. Try again.')
    } finally {
      setRouteBusy(false)
    }
  }

  async function removeRoute() {
    if (!group || !window.confirm('Remove the route?')) return
    const res = await fetch(`${serverUrl}/sessions/${group.sessionId}/route`, { method: 'DELETE', headers: apiHeaders() }).catch(() => null)
    if (res?.ok) setRoute(null)
    else setError('Couldn’t remove the route. Try again.')
  }

  if (!group) {
    return (
      <main style={page}>
        <h1 style={title}>Group admin</h1>
        {denied ? (
          <>
            <p style={note}>Only the group&rsquo;s organiser can see this page. Sign in with the organiser&rsquo;s account.</p>
            {!session && <button type="button" style={primaryButton} onClick={() => setSignInOpen(true)}>Sign in</button>}
          </>
        ) : <p style={note}>{error ?? 'Loading…'}</p>}
        {signInOpen && <SignInPanel serverUrl={serverUrl} onClose={() => setSignInOpen(false)} />}
      </main>
    )
  }

  const sharing = entrants?.filter(e => e.state === 'sharing').length ?? 0
  const notSeen = entrants?.filter(e => e.notSeen).length ?? 0

  return (
    <main style={page}>
      <h1 style={title}>{group.name}</h1>
      {entrants && (
        <p style={summary}>
          {entrants.length} joined &middot; {sharing} sharing{notSeen > 0 && <b style={notSeenText}> &middot; {notSeen} not seen</b>}
        </p>
      )}
      {error && <p style={errorText}>{error}</p>}

      <div ref={containerRef} style={mapBox} role="img" aria-label="Map of the runners" />

      <section style={block}>
        <h2 style={heading}>Runners</h2>
        {entrants?.length === 0 && <p style={note}>Nobody has joined yet.</p>}
        {entrants && entrants.length > 0 && (
          <table style={table}>
            <thead>
              <tr>
                <th style={th}>{group.shownBy === 'number' ? 'Bib' : 'Initials'}</th>
                <th style={th}>Name</th>
                <th style={th}>Status</th>
              </tr>
            </thead>
            <tbody>
              {entrants.map(e => (
                <tr
                  key={e.userId}
                  style={{ ...(e.notSeen ? notSeenRow : null), ...(e.userId === selectedId ? selectedRow : null), cursor: e.latitude === null ? 'default' : 'pointer' }}
                  onClick={() => select(e)}
                >
                  <td style={{ ...td, ...bib }}>{label(e)}</td>
                  <td style={td}>{e.name ?? ''}</td>
                  <td style={{ ...td, ...(e.notSeen ? notSeenText : null) }}>{stateWords(e, now)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      <section style={block}>
        <h2 style={heading}>Route</h2>
        <p style={note}>{route ? 'A route is on the map.' : 'No route yet. Upload a GPX file to draw it on the map.'}</p>
        <label style={{ ...primaryButton, display: 'inline-block', opacity: routeBusy ? 0.6 : 1 }}>
          {routeBusy ? 'Uploading…' : route ? 'Replace GPX' : 'Upload GPX'}
          <input
            type="file"
            accept=".gpx,application/gpx+xml,application/xml,text/xml"
            style={{ display: 'none' }}
            disabled={routeBusy}
            onChange={e => { void pickRoute(e.target.files?.[0]); e.target.value = '' }}
          />
        </label>
        {route && <button type="button" style={removeButton} onClick={() => void removeRoute()}>Remove route</button>}
      </section>
    </main>
  )
}

// A runner on the map: a small dot at their position, and the bib off to one side on a light line to the dot. The
// element has no size of its own, so the marker's point is the dot's centre.
const LABEL_DX = 26
const LABEL_DY = -18

function makePin(): HTMLElement {
  const root = document.createElement('div')
  root.style.cssText = 'width:0;height:0;position:relative;'
  root.innerHTML = `
    <svg width="${LABEL_DX}" height="${-LABEL_DY}" style="position:absolute;left:0;bottom:0;overflow:visible;pointer-events:none">
      <line x1="0" y1="${-LABEL_DY}" x2="${LABEL_DX}" y2="0" stroke="rgba(31,51,80,.45)" stroke-width="1.5"/>
    </svg>
    <div data-dot style="position:absolute;left:-5px;top:-5px;width:10px;height:10px;border-radius:50%;border:2px solid #fff;box-sizing:content-box;margin:-2px 0 0 -2px;box-shadow:0 0 3px rgba(0,0,0,.5)"></div>
    <div data-label style="position:absolute;left:${LABEL_DX + 3}px;top:${LABEL_DY}px;transform:translateY(-50%);color:${NAVY};background:rgba(255,255,255,.88);font:700 13px 'Space Mono',ui-monospace,Menlo,monospace;padding:1px 5px;border-radius:4px;white-space:nowrap;box-shadow:0 1px 2px rgba(0,0,0,.25)"></div>`
  return root
}

function paintPin(root: HTMLElement, entrant: Entrant) {
  const dot = root.querySelector<HTMLElement>('[data-dot]')!
  dot.style.background = entrant.notSeen ? NOT_SEEN : NAVY
  root.querySelector<HTMLElement>('[data-label]')!.textContent = label(entrant)
}

/** The bib, or the name the group sees them by. */
function label(entrant: Entrant): string {
  return entrant.raceNumber ?? entrant.displayName
}

const NAVY = '#1F3350'
const NOT_SEEN = '#B35A00'

const page: CSSProperties = {
  maxWidth: 960, margin: '0 auto', padding: '20px 16px 48px', boxSizing: 'border-box', color: NAVY,
  fontFamily: '-apple-system, BlinkMacSystemFont, "SF Pro Text", system-ui, sans-serif',
}
const title: CSSProperties = { margin: 0, fontSize: 26, fontWeight: 800, overflowWrap: 'anywhere' }
const summary: CSSProperties = { margin: '6px 0 12px', fontSize: 16 }
const note: CSSProperties = { margin: '10px 0', fontSize: 14, lineHeight: 1.45, color: '#4A5568' }
const errorText: CSSProperties = { margin: '10px 0', color: '#B91C1C', fontWeight: 600 }
const mapBox: CSSProperties = { height: 420, borderRadius: 10, overflow: 'hidden', background: '#e8eef5' }
const block: CSSProperties = { marginTop: 24 }
const heading: CSSProperties = { margin: '0 0 8px', fontSize: 18, fontWeight: 800 }
const table: CSSProperties = { width: '100%', borderCollapse: 'collapse', fontSize: 15 }
const th: CSSProperties = { textAlign: 'left', padding: '8px', borderBottom: '2px solid rgba(31,51,80,.3)', fontSize: 13, color: '#4A5568' }
const td: CSSProperties = { padding: '10px 8px', borderBottom: '1px solid rgba(31,51,80,.15)' }
const bib: CSSProperties = { fontFamily: '"Space Mono", ui-monospace, Menlo, monospace', fontWeight: 700, fontSize: 17 }
const notSeenRow: CSSProperties = { background: 'rgba(224,120,0,.12)' }
const selectedRow: CSSProperties = { outline: `2px solid ${NAVY}`, outlineOffset: -2 }
const notSeenText: CSSProperties = { color: NOT_SEEN, fontWeight: 700 }
const primaryButton: CSSProperties = {
  marginTop: 8, padding: '12px 20px', fontSize: 16, fontWeight: 700, background: NAVY, color: '#fff', border: 'none',
  borderRadius: 10, cursor: 'pointer',
}
const removeButton: CSSProperties = {
  marginLeft: 10, padding: '11px 16px', fontSize: 15, background: 'none', color: '#B91C1C',
  border: '1px solid #B91C1C', borderRadius: 10, cursor: 'pointer',
}
