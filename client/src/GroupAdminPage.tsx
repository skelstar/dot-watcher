import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type FormEvent } from 'react'
import { Map as MapLibreMap, LngLatBounds, Marker } from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { apiHeaders } from './apiHeaders.ts'
import { useAuthSession } from './useAuthSession.ts'
import MapStyleToggle from './MapStyleToggle.tsx'
import Terrain3DToggle from './Terrain3DToggle.tsx'
import { useTerrain3d, TERRAIN_MAX_PITCH } from './useTerrain3d.ts'
import { MAP_STYLES, DEFAULT_MAP_STYLE_ID, LINZ_ATTRIBUTION, LEGAL_LINKS_ATTRIBUTION, type MapStyleId } from './map/mapStyle.ts'
import SignInPanel from './SignInPanel.tsx'
import { readAdminToken } from './adminToken.ts'
import { lastSeenWords, mapName, type Entrant } from './entrants.ts'
import { parseGpxCoordinates, parseGpxWaypoints, type GpxWaypoint } from './gpx.ts'
import { useRouteLayer } from './useRouteLayer.ts'
import { useWaypointLayer } from './useWaypointLayer.ts'
import { indexRoute, kilometres, progressAlongRoute } from './routeProgress.ts'

interface Props {
  serverUrl: string
  inviteCode: string
}

/** What GET /group-admin/{code} sends. */
/** One line of the organiser's name list: GET /sessions/{id}/roster. */
interface RosterEntry {
  raceNumber: string
  name: string
  shortName?: string | null
}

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
 * An admin signed in on /admin in this tab can see and change any group here without signing in.
 */
export default function GroupAdminPage({ serverUrl, inviteCode }: Props) {
  const session = useAuthSession()
  const [adminToken, setAdminToken] = useState(() => readAdminToken() || null)
  // Every call goes as the admin when this tab is signed in as one, else as whoever is signed in.
  const authHeaders = useCallback(() => adminToken ? apiHeaders(adminToken, 'web-admin') : apiHeaders(), [adminToken])
  const [group, setGroup] = useState<GroupInfo | null>(null)
  const [denied, setDenied] = useState(false)
  const [entrants, setEntrants] = useState<Entrant[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [signInOpen, setSignInOpen] = useState(false)
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [roster, setRoster] = useState<RosterEntry[]>([])
  const [editing, setEditing] = useState<{ bib: string; name: string; shortName: string; listed: boolean; isNew: boolean } | null>(null)
  const [route, setRoute] = useState<[number, number][] | null>(null)
  const [waypoints, setWaypoints] = useState<GpxWaypoint[] | null>(null)
  const [routeBusy, setRouteBusy] = useState(false)
  const [now, setNow] = useState(() => Date.now())

  const mapRef = useRef<MapLibreMap | null>(null)
  const containerRef = useRef<HTMLDivElement>(null)
  const markersRef = useRef(new Map<string, Marker>())
  const fittedRef = useRef(false)
  const [mapReady, setMapReady] = useState(false)
  // Runners whose map label has been tapped open to show their name too; it stays open until tapped again.
  const [expanded, setExpanded] = useState<ReadonlySet<string>>(() => new Set())
  const terrain = useTerrain3d(mapRef)
  const attachTerrain = terrain.attach
  const [mapStyleId, setMapStyleId] = useState<MapStyleId>(DEFAULT_MAP_STYLE_ID)

  // Who is asking decides everything: look the group up whenever the sign-in changes.
  useEffect(() => {
    let cancelled = false
    setGroup(null)
    setEntrants(null)
    setDenied(false)
    if (!session && !adminToken) {
      setDenied(true)
      return
    }
    fetch(`${serverUrl}/group-admin/${encodeURIComponent(inviteCode)}`, { headers: authHeaders() })
      .then(async res => {
        if (cancelled) return
        // A stale admin token: carry on as whoever is signed in.
        if (res.status === 401 && adminToken) setAdminToken(null)
        else if (res.ok) setGroup(await res.json() as GroupInfo)
        else setDenied(true)
      })
      .catch(() => { if (!cancelled) setError('No connection.') })
    return () => { cancelled = true }
  }, [serverUrl, inviteCode, session?.accessToken, adminToken]) // eslint-disable-line react-hooks/exhaustive-deps

  const loadEntrants = useCallback(async (sessionId: string) => {
    const res = await fetch(`${serverUrl}/sessions/${sessionId}/entrants`, { headers: authHeaders() })
    if (!res.ok) throw new Error(`HTTP ${res.status}`)
    setEntrants(await res.json() as Entrant[])
  }, [serverUrl, authHeaders])

  const loadRoster = useCallback(async (sessionId: string) => {
    const res = await fetch(`${serverUrl}/sessions/${sessionId}/roster`, { headers: authHeaders() })
    if (res.ok) setRoster(await res.json() as RosterEntry[])
  }, [serverUrl, authHeaders])

  const loadRoute = useCallback(async (sessionId: string) => {
    const res = await fetch(`${serverUrl}/sessions/${sessionId}/route`, { headers: authHeaders() })
    const gpx = res.ok ? await res.text() : null
    setRoute(gpx === null ? null : parseGpxCoordinates(gpx))
    setWaypoints(gpx === null ? null : parseGpxWaypoints(gpx))
  }, [serverUrl, authHeaders])

  const sessionId = group?.sessionId
  useEffect(() => {
    if (!sessionId) return
    let cancelled = false
    async function tick() {
      try {
        await Promise.all([loadEntrants(sessionId!), loadRoster(sessionId!)])
        if (!cancelled) setError(null)
      } catch {
        if (!cancelled) setError('Couldn’t load the runners. Will keep trying.')
      }
      if (!cancelled) setNow(Date.now())
    }
    void tick()
    void loadRoute(sessionId!).catch(() => undefined)
    const id = setInterval(() => { if (!document.hidden) void tick() }, POLL_MS)
    return () => { cancelled = true; clearInterval(id) }
  }, [sessionId, loadEntrants, loadRoster, loadRoute])

  // The map is made once the group is known, since its container only exists then.
  useEffect(() => {
    if (!group || !containerRef.current) return
    // The same map as the watch page: LINZ topo (or aerial), with LINZ's attribution always showing.
    const map = new MapLibreMap({
      container: containerRef.current,
      style: MAP_STYLES[DEFAULT_MAP_STYLE_ID].url,
      center: [174.78, -41.29],
      zoom: 4,
      maxPitch: TERRAIN_MAX_PITCH, // tilting by hand turns 3D terrain on, as on the watch page
      attributionControl: { compact: false, customAttribution: [LEGAL_LINKS_ATTRIBUTION, LINZ_ATTRIBUTION] },
    })
    attachTerrain(map)
    setMapStyleId(DEFAULT_MAP_STYLE_ID)
    mapRef.current = map
    const markers = markersRef.current
    map.once('load', () => setMapReady(true))
    // The box changes size when the columns wrap or stack, which isn't a window resize, so watch it directly.
    const observer = new ResizeObserver(() => map.resize())
    observer.observe(containerRef.current)
    return () => {
      observer.disconnect()
      markers.forEach(m => m.remove())
      markers.clear()
      map.remove()
      mapRef.current = null
      fittedRef.current = false
      setMapReady(false)
    }
  }, [group, attachTerrain])

  // Route on the map; it frames the map only until runners have positions.
  const anyPosition = entrants?.some(e => e.latitude !== null) ?? false
  useRouteLayer(mapRef, mapReady ? route : null, !anyPosition)
  useWaypointLayer(mapRef, mapReady ? waypoints : null)

  // One marker per runner with a position, labelled with the bib (or whoever they go by). Tapping the label adds
  // the name, and tapping it again takes the name away.
  useEffect(() => {
    const map = mapRef.current
    if (!map || !mapReady || !entrants) return
    const markers = markersRef.current
    const live = new Set<string>()
    const bounds = new LngLatBounds()
    const listed = new Map(roster.map(r => [r.raceNumber, r]))
    for (const e of entrants) {
      if (e.latitude === null || e.longitude === null) continue
      live.add(e.userId)
      bounds.extend([e.longitude, e.latitude])
      // The map's name is the organiser's short name, else the first word of whichever name we have.
      const entry = e.raceNumber ? listed.get(e.raceNumber) : undefined
      const name = mapName(e.name ?? entry?.name ?? null, e.name ? null : entry?.shortName)
      const existing = markers.get(e.userId)
      if (existing) {
        existing.setLngLat([e.longitude, e.latitude])
        paintPin(existing.getElement(), e, expanded.has(e.userId) ? name : null)
      } else {
        const el = makePin(() => setExpanded(prev => {
          const next = new Set(prev)
          if (!next.delete(e.userId)) next.add(e.userId)
          return next
        }))
        paintPin(el, e, expanded.has(e.userId) ? name : null)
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
  }, [entrants, roster, expanded, mapReady])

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
  // The table: everyone who has joined, with the organiser's name when the runner gave none, then names whose bib
  // nobody has joined with yet.
  const rows = useMemo(() => {
    const names = new Map(roster.map(r => [r.raceNumber, r.name]))
    const joined = new Set<string>()
    // With a route, whoever is furthest along it comes first; people with no position follow, in the server's order.
    const index = route && route.length > 1 ? indexRoute(route) : null
    const progress = (e: Entrant) =>
      index && e.latitude !== null && e.longitude !== null ? progressAlongRoute(index, e.longitude, e.latitude) : null
    const ordered = (entrants ?? []).map((entrant, position) => ({ entrant, position, along: progress(entrant) }))
    if (index) {
      ordered.sort((a, b) => (a.along === null ? 1 : 0) - (b.along === null ? 1 : 0) || (b.along ?? 0) - (a.along ?? 0) || a.position - b.position)
    }
    const fromEntrants = ordered.map(({ entrant, along }) => {
      if (entrant.raceNumber) joined.add(entrant.raceNumber)
      const listed = entrant.raceNumber ? names.get(entrant.raceNumber) ?? null : null
      return { key: entrant.userId, bib: label(entrant), name: entrant.name ?? listed, entrant, along, editBib: entrant.raceNumber, listed: listed !== null }
    })
    const notJoined = roster
      .filter(r => !joined.has(r.raceNumber))
      .map(r => ({ key: `roster-${r.raceNumber}`, bib: r.raceNumber, name: r.name, entrant: null, along: null, editBib: r.raceNumber, listed: true }))
    return [...fromEntrants, ...notJoined]
  }, [entrants, roster, route])

  function changeMapStyle(next: MapStyleId) {
    setMapStyleId(next)
    mapRef.current?.setStyle(MAP_STYLES[next].url)
  }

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

  // Saves a name from the edit dialog. Returns an error to show in the dialog, or null when it went through.
  async function saveName(bib: string, name: string, shortName: string): Promise<string | null> {
    if (!group) return 'Couldn\u2019t save that. Try again.'
    const res = await fetch(`${serverUrl}/sessions/${group.sessionId}/roster/${encodeURIComponent(bib)}`, {
      method: 'PUT',
      headers: { ...authHeaders(), 'Content-Type': 'application/json' },
      body: JSON.stringify({ name, shortName: shortName || null }),
    }).catch(() => null)
    if (!res) return 'No connection. Try again.'
    if (!res.ok) return ((await res.json().catch(() => null)) as { error?: string } | null)?.error ?? 'Couldn\u2019t save that. Try again.'
    await loadRoster(group.sessionId)
    return null
  }

  async function removeName(bib: string) {
    if (!group) return
    const res = await fetch(`${serverUrl}/sessions/${group.sessionId}/roster/${encodeURIComponent(bib)}`, { method: 'DELETE', headers: authHeaders() }).catch(() => null)
    if (res?.ok || res?.status === 404) await loadRoster(group.sessionId)
    else setError('Couldn\u2019t remove that name. Try again.')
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
        headers: { ...authHeaders(), 'Content-Type': 'application/gpx+xml' },
        body: gpx,
      })
      if (!res.ok) throw new Error('Upload failed. Try again.')
      await loadRoute(group.sessionId)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Upload failed. Try again.')
    } finally {
      setRouteBusy(false)
    }
  }

  async function removeRoute() {
    if (!group || !window.confirm('Remove the route?')) return
    const res = await fetch(`${serverUrl}/sessions/${group.sessionId}/route`, { method: 'DELETE', headers: authHeaders() }).catch(() => null)
    if (res?.ok) { setRoute(null); setWaypoints(null) }
    else setError('Couldn’t remove the route. Try again.')
  }

  if (!group) {
    return (
      <div style={scroller}>
      <main style={page}>
        <h1 style={title}>Group admin</h1>
        {denied && adminToken ? <p style={note}>No running group has this code.</p> : denied ? (
          <>
            <p style={note}>Only the group&rsquo;s organiser can see this page. Sign in with the organiser&rsquo;s account.</p>
            {session && <p style={note}>You&rsquo;re signed in as {session.user.displayName || session.user.username}, who doesn&rsquo;t organise this group.</p>}
            <button type="button" style={primaryButton} onClick={() => setSignInOpen(true)}>{session ? 'Use a different account' : 'Sign in'}</button>
          </>
        ) : <p style={note}>{error ?? 'Loading…'}</p>}
        {signInOpen && <SignInPanel serverUrl={serverUrl} onClose={() => setSignInOpen(false)} />}
      </main>
    </div>
    )
  }

  const sharing = entrants?.filter(e => e.state === 'sharing').length ?? 0
  const notSeen = entrants?.filter(e => e.notSeen).length ?? 0

  return (
    <div style={scroller}>
      <main style={page}>
      <h1 style={title}>{group.name}</h1>
      {adminToken && <p style={note}>You&rsquo;re here as the admin. Anything you change, you change for the organiser too.</p>}
      <p><a href={`/group/replay/${encodeURIComponent(inviteCode)}`}>Watch replay</a></p>
      {entrants && (
        <p style={summary}>
          {entrants.length} joined &middot; {sharing} sharing{notSeen > 0 && <b style={notSeenText}> &middot; {notSeen} not seen</b>}
        </p>
      )}
      {error && <p style={errorText}>{error}</p>}

      <div style={columns}>
        <div style={leftColumn}>
          <div style={mapBox}>
            <div ref={containerRef} style={{ width: '100%', height: '100%' }} role="img" aria-label="Map of the runners" />
            <MapStyleToggle styleId={mapStyleId} onToggle={changeMapStyle} top={10} />
            <Terrain3DToggle enabled={terrain.enabled} onToggle={terrain.toggle} top={45} />
          </div>
        </div>

        <section style={rightColumn}>
          <div style={headingRow}>
            <h2 style={{ ...heading, margin: 0 }}>Runners</h2>
            <button type="button" style={{ ...primaryButton, marginTop: 0, padding: '9px 18px' }} onClick={() => setEditing({ bib: '', name: '', shortName: '', listed: false, isNew: true })}>
              Add
            </button>
          </div>
          {rows.length === 0 && <p style={note}>Nobody has joined yet. Press Add to enter a name and bib, or wait for runners to join in the app.</p>}
          {rows.length > 0 && (
            <div style={tableScroll}>
            <table style={table}>
              <thead>
                <tr>
                  <th style={th}>{group.shownBy === 'number' ? 'Bib' : 'Initials'}</th>
                  <th style={th}>Name</th>
                  <th style={th}>Last seen</th>
                  {route && <th style={{ ...th, textAlign: 'right' }}>Distance</th>}
                  <th style={th} aria-label="Actions" />
                </tr>
              </thead>
              <tbody>
                {rows.map(row => (
                  <tr
                    key={row.key}
                    style={{ ...(row.entrant?.notSeen ? notSeenRow : null), ...(row.entrant && row.entrant.userId === selectedId ? selectedRow : null), cursor: row.entrant?.latitude == null ? 'default' : 'pointer' }}
                    onClick={() => row.entrant && select(row.entrant)}
                  >
                    <td style={{ ...td, ...bib }}>{row.bib}</td>
                    <td style={td}>{row.name ?? ''}</td>
                    <td style={{ ...td, ...(row.entrant?.notSeen ? notSeenText : null) }}>{(row.entrant && lastSeenWords(row.entrant, now)) || '–'}</td>
                    {route && <td style={{ ...td, textAlign: 'right', whiteSpace: 'nowrap' }}>{row.along === null ? '–' : kilometres(row.along)}</td>}
                    <td style={{ ...td, textAlign: 'right' }}>
                      {row.editBib && (
                        <button
                          type="button"
                          style={linkButton}
                          aria-label={`Edit the name for ${row.bib}`}
                          onClick={e => { e.stopPropagation(); setEditing({ bib: row.editBib!, name: roster.find(r => r.raceNumber === row.editBib)?.name ?? '', shortName: roster.find(r => r.raceNumber === row.editBib)?.shortName ?? '', listed: row.listed, isNew: false }) }}
                        >
                          Edit
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            </div>
          )}
          {route && rows.length > 0 && (
            <p style={disclaimer}>
              Distance is how far along the route the point nearest each runner&rsquo;s last position is. It is a guide only
              and may be wrong: GPS error moves the nearest point, and where the route doubles back or passes close to itself
              a runner can be placed on the wrong stretch. Don&rsquo;t rely on it for race decisions.
            </p>
          )}

          <div style={block}>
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
          </div>
        </section>
      </div>

      {editing && (
        <EditNameDialog
          bib={editing.bib}
          isNew={editing.isNew}
          initialName={editing.name}
          initialShortName={editing.shortName}
          canRemove={editing.listed}
          onSave={saveName}
          onRemove={async bib => { await removeName(bib) }}
          onClose={() => setEditing(null)}
        />
      )}
    </main>
    </div>
  )
}

/** A dialog to add a bib and name, or to change or remove the name for one bib (the bib is then fixed). */
function EditNameDialog({ bib: initialBib, isNew, initialName, initialShortName, canRemove, onSave, onRemove, onClose }: {
  bib: string
  isNew: boolean
  initialName: string
  initialShortName: string
  canRemove: boolean
  onSave: (bib: string, name: string, shortName: string) => Promise<string | null>
  onRemove: (bib: string) => Promise<void>
  onClose: () => void
}) {
  const ref = useRef<HTMLDialogElement>(null)
  const [bib, setBib] = useState(initialBib)
  const [name, setName] = useState(initialName)
  const [shortName, setShortName] = useState(initialShortName)
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)

  useEffect(() => {
    const dialog = ref.current
    if (dialog && !dialog.open) dialog.showModal()
  }, [])

  async function submit(event: FormEvent) {
    event.preventDefault()
    const cleanBib = bib.replace(/\s+/g, '').toUpperCase()
    if (busy || !name.trim() || !cleanBib) return
    setBusy(true)
    const error = await onSave(cleanBib, name.trim(), shortName.trim())
    setBusy(false)
    if (error) setProblem(error)
    else onClose()
  }

  async function remove() {
    if (busy) return
    setBusy(true)
    await onRemove(bib)
    setBusy(false)
    onClose()
  }

  return (
    <dialog
      ref={ref}
      style={dialogBox}
      onClose={onClose}
      // A tap on the dimmed area outside the box closes it; the form inside stops being the target.
      onClick={e => { if (e.target === ref.current) ref.current?.close() }}
      aria-label={isNew ? 'Add a runner' : `Name for ${initialBib}`}
    >
      <form onSubmit={e => void submit(e)}>
        {isNew ? (
          <input
            style={{ ...field, width: '100%', marginBottom: 10, fontFamily: '"Space Mono", ui-monospace, Menlo, monospace' }}
            value={bib}
            onChange={e => setBib(e.target.value)}
            placeholder="Bib number"
            aria-label="Bib number"
            maxLength={8}
            autoCapitalize="characters"
            autoComplete="off"
            autoFocus
          />
        ) : (
          <h2 style={{ ...heading, fontFamily: '"Space Mono", ui-monospace, Menlo, monospace' }}>{initialBib}</h2>
        )}
        <input
          style={{ ...field, width: '100%' }}
          value={name}
          onChange={e => setName(e.target.value)}
          placeholder="Name"
          aria-label="Name"
          maxLength={40}
          autoComplete="off"
          autoFocus={!isNew}
        />
        <input
          style={{ ...field, width: '100%', marginTop: 10 }}
          value={shortName}
          onChange={e => setShortName(e.target.value)}
          placeholder="Short name (shown on the map)"
          aria-label="Short name"
          maxLength={12}
          autoComplete="off"
        />
        <p style={{ ...note, margin: '6px 0 0' }}>Optional. Without one, the map shows the first word of the name.</p>
        {problem && <p style={errorText}>{problem}</p>}
        <div style={dialogButtons}>
          {canRemove && <button type="button" style={{ ...removeButton, marginLeft: 0 }} onClick={() => void remove()} disabled={busy}>Remove name</button>}
          <span style={{ flex: 1 }} />
          <button type="button" style={cancelButton} onClick={() => ref.current?.close()}>Cancel</button>
          <button type="submit" style={{ ...primaryButton, marginTop: 0 }} disabled={busy || !name.trim() || !bib.trim()}>Save</button>
        </div>
      </form>
    </dialog>
  )
}

// A runner on the map: a small dot at their position, and the bib off to one side on a light line to the dot. The
// element has no size of its own, so the marker's point is the dot's centre.
const LABEL_DX = 26
const LABEL_DY = -18

function makePin(onTapLabel: () => void): HTMLElement {
  const root = document.createElement('div')
  root.style.cssText = 'width:0;height:0;position:relative;'
  root.innerHTML = `
    <svg width="${LABEL_DX}" height="${-LABEL_DY}" style="position:absolute;left:0;bottom:0;overflow:visible;pointer-events:none">
      <line x1="0" y1="${-LABEL_DY}" x2="${LABEL_DX}" y2="0" stroke="rgba(31,51,80,.45)" stroke-width="1.5"/>
    </svg>
    <div data-dot style="position:absolute;left:-5px;top:-5px;width:10px;height:10px;border-radius:50%;border:2px solid #fff;box-sizing:content-box;margin:-2px 0 0 -2px;box-shadow:0 0 3px rgba(0,0,0,.5)"></div>
    <div data-label style="position:absolute;left:${LABEL_DX + 3}px;top:${LABEL_DY}px;transform:translateY(-50%);color:${NAVY};background:rgba(255,255,255,.88);font:700 13px 'Space Mono',ui-monospace,Menlo,monospace;padding:1px 5px;border-radius:4px;white-space:nowrap;box-shadow:0 1px 2px rgba(0,0,0,.25);cursor:pointer;user-select:none"></div>`
  root.querySelector<HTMLElement>('[data-label]')!.addEventListener('click', event => { event.stopPropagation(); onTapLabel() })
  return root
}

function paintPin(root: HTMLElement, entrant: Entrant, name: string | null) {
  const dot = root.querySelector<HTMLElement>('[data-dot]')!
  dot.style.background = entrant.notSeen ? NOT_SEEN : NAVY
  root.querySelector<HTMLElement>('[data-label]')!.textContent = name ? `${label(entrant)} · ${name}` : label(entrant)
}

/** The bib, or the name the group sees them by. */
function label(entrant: Entrant): string {
  return entrant.raceNumber ?? entrant.displayName
}

const NAVY = '#1F3350'
const NOT_SEEN = '#B35A00'

// The app's html, body and #root don't scroll (the map pages are full screen), so this page scrolls in its own box.
const scroller: CSSProperties = { height: '100%', overflowY: 'auto', WebkitOverflowScrolling: 'touch' }

const page: CSSProperties = {
  maxWidth: 1280, margin: '0 auto', padding: '20px 16px 48px', boxSizing: 'border-box', color: NAVY,
  fontFamily: '-apple-system, BlinkMacSystemFont, "SF Pro Text", system-ui, sans-serif',
}
const title: CSSProperties = { margin: 0, fontSize: 26, fontWeight: 800, overflowWrap: 'anywhere' }
const summary: CSSProperties = { margin: '6px 0 12px', fontSize: 16 }
const disclaimer: CSSProperties = { margin: '10px 0 0', fontSize: 12, lineHeight: 1.45, color: '#6B7280' }
const note: CSSProperties = { margin: '10px 0', fontSize: 14, lineHeight: 1.45, color: '#4A5568' }
const errorText: CSSProperties = { margin: '10px 0', color: '#B91C1C', fontWeight: 600 }
const columns: CSSProperties = { display: 'flex', flexWrap: 'wrap', gap: 24, alignItems: 'flex-start' }
const leftColumn: CSSProperties = { flex: '1 1 520px', minWidth: 0 }
const rightColumn: CSSProperties = { flex: '1 1 360px', minWidth: 0 }
const headingRow: CSSProperties = { display: 'flex', alignItems: 'center', justifyContent: 'space-between', marginBottom: 8 }
const mapBox: CSSProperties = { position: 'relative', height: 'clamp(300px, 55vh, 620px)', borderRadius: 10, overflow: 'hidden', background: '#e8eef5' }
const block: CSSProperties = { marginTop: 24 }
const heading: CSSProperties = { margin: '0 0 8px', fontSize: 18, fontWeight: 800 }
const table: CSSProperties = { width: '100%', borderCollapse: 'collapse', fontSize: 15 }
const th: CSSProperties = { textAlign: 'left', padding: '8px 6px', borderBottom: '2px solid rgba(31,51,80,.3)', fontSize: 13, color: '#4A5568' }
const tableScroll: CSSProperties = { overflowX: 'auto' }
const td: CSSProperties = { padding: '10px 6px', borderBottom: '1px solid rgba(31,51,80,.15)' }
const bib: CSSProperties = { fontFamily: '"Space Mono", ui-monospace, Menlo, monospace', fontWeight: 700, fontSize: 17 }
const field: CSSProperties = {
  boxSizing: 'border-box', padding: '10px 12px', fontSize: 16, border: '1px solid #c6c6c8', borderRadius: 10, color: NAVY,
}
const dialogBox: CSSProperties = { margin: 'auto', width: 'min(360px, calc(100vw - 32px))', padding: 20, border: 'none', borderRadius: 14, color: NAVY, boxShadow: '0 10px 40px rgba(0,0,0,.35)' }
const dialogButtons: CSSProperties = { display: 'flex', gap: 8, alignItems: 'center', marginTop: 16 }
const cancelButton: CSSProperties = { padding: '11px 16px', fontSize: 15, background: 'none', color: NAVY, border: '1px solid #c6c6c8', borderRadius: 10, cursor: 'pointer' }
const linkButton: CSSProperties = { background: 'none', border: 'none', color: '#4A5568', fontSize: 13, cursor: 'pointer', textDecoration: 'underline' }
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
