import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties } from 'react'
import { Map as MapLibreMap, Marker } from 'maplibre-gl'
import 'maplibre-gl/dist/maplibre-gl.css'
import { apiHeaders } from './apiHeaders.ts'
import { readAdminToken } from './adminToken.ts'
import { useAuthSession } from './useAuthSession.ts'
import { OSM_STYLE } from './JoinLocationPicker.tsx'
import SignInPanel from './SignInPanel.tsx'
import { stateWords, type Entrant } from './entrants.ts'

interface Props {
  serverUrl: string
  sessionId: string
}

// How often the list asks again while the page is open.
const POLL_MS = 30_000

type Access = { kind: 'admin'; token: string } | { kind: 'organiser' }

/**
 * The organiser's screen (.ai/plans/scan-and-run.md, step 7), at /organise/{sessionId}: everyone in the group, with
 * whether they've started, are sharing or have stopped, and when the server last heard from them. "Not seen" (sharing,
 * but nothing for 15 minutes) goes to the top. Tap someone for their last position; remove them or free their number.
 * An admin reaches it from the Groups tab with the admin token in this tab; the organiser signs in on the web. The
 * server shows it to nobody else. Laid out for a phone first.
 */
export default function OrganiserPage({ serverUrl, sessionId }: Props) {
  const session = useAuthSession()
  const [entrants, setEntrants] = useState<Entrant[] | null>(null)
  const [access, setAccess] = useState<Access | null>(null)
  const [denied, setDenied] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [query, setQuery] = useState('')
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [signInOpen, setSignInOpen] = useState(false)
  const [groupName, setGroupName] = useState(() => new URLSearchParams(window.location.search).get('name'))
  const [now, setNow] = useState(() => Date.now())

  // Admin token first (this tab's admin sign-in), then the signed-in organiser.
  const load = useCallback(async () => {
    const adminToken = readAdminToken()
    if (adminToken) {
      const res = await fetch(`${serverUrl}/admin/groups/${sessionId}/entrants`, { headers: apiHeaders(adminToken, 'web-admin') })
      if (res.ok) {
        setAccess({ kind: 'admin', token: adminToken })
        setEntrants(await res.json() as Entrant[])
        setDenied(false)
        return
      }
    }
    const res = await fetch(`${serverUrl}/sessions/${sessionId}/entrants`, { headers: apiHeaders() })
    if (res.ok) {
      setAccess({ kind: 'organiser' })
      setEntrants(await res.json() as Entrant[])
      setDenied(false)
    } else if (res.status === 401 || res.status === 404) {
      setDenied(true)
    } else {
      setError(`Couldn't load the list (HTTP ${res.status}).`)
    }
  }, [serverUrl, sessionId])

  useEffect(() => {
    let cancelled = false
    async function tick() {
      try {
        await load()
        if (!cancelled) setError(null)
      } catch {
        if (!cancelled) setError('No connection. The list will update when it comes back.')
      }
      if (!cancelled) setNow(Date.now())
    }
    void tick()
    const id = setInterval(() => { if (!document.hidden) void tick() }, POLL_MS)
    return () => { cancelled = true; clearInterval(id) }
    // A sign-in on this page changes who is asking.
  }, [load, session?.accessToken])

  // The organiser's own groups name this one, when the link didn't.
  useEffect(() => {
    if (groupName || access?.kind !== 'organiser') return
    fetch(`${serverUrl}/me/sessions`, { headers: apiHeaders() })
      .then(res => (res.ok ? res.json() as Promise<{ sessionId: string; sessionName: string }[]> : []))
      .then(groups => { const found = groups.find(g => g.sessionId === sessionId); if (found) setGroupName(found.sessionName) })
      .catch(() => undefined)
  }, [serverUrl, sessionId, access, groupName])

  const shown = useMemo(() => {
    const q = query.trim().toUpperCase()
    if (!entrants || !q) return entrants ?? []
    return entrants.filter(e => [e.raceNumber, e.name, e.displayName].some(v => v?.toUpperCase().includes(q)))
  }, [entrants, query])

  const selected = entrants?.find(e => e.userId === selectedId) ?? null

  async function remove(entrant: Entrant) {
    const who = label(entrant)
    const words = entrant.raceNumber
      ? `Remove ${who}? This frees the number, so they can join again, on a new phone say.`
      : `Remove ${who} from the group?`
    if (!window.confirm(words) || !access) return
    const url = access.kind === 'admin'
      ? `${serverUrl}/admin/groups/${sessionId}/members/${entrant.userId}`
      : `${serverUrl}/sessions/${sessionId}/members/${entrant.userId}`
    const headers = access.kind === 'admin' ? apiHeaders(access.token, 'web-admin') : apiHeaders()
    const res = await fetch(url, { method: 'DELETE', headers }).catch(() => null)
    if (!res?.ok) {
      setError(`Couldn't remove ${who}. Try again.`)
      return
    }
    if (selectedId === entrant.userId) setSelectedId(null)
    await load().catch(() => undefined)
  }

  if (denied) {
    return (
      <main style={page}>
        <h1 style={title}>Entrants</h1>
        <p style={note}>Only the group&rsquo;s organiser, or an admin, can see who has joined. Sign in with the organiser&rsquo;s account.</p>
        <button type="button" style={primaryButton} onClick={() => setSignInOpen(true)}>Sign in</button>
        {signInOpen && <SignInPanel serverUrl={serverUrl} onClose={() => setSignInOpen(false)} />}
      </main>
    )
  }

  const notSeen = entrants?.filter(e => e.notSeen).length ?? 0
  const sharing = entrants?.filter(e => e.state === 'sharing').length ?? 0

  return (
    <main style={page}>
      <h1 style={title}>{groupName ?? 'Entrants'}</h1>
      {entrants && (
        <p style={summary}>
          {entrants.length} joined &middot; {sharing} sharing{notSeen > 0 && <b style={notSeenText}> &middot; {notSeen} not seen</b>}
        </p>
      )}
      <p style={note}>
        This only covers people who joined in the app. &ldquo;Not seen&rdquo; may just mean no signal or a flat battery.
        Keep your normal race checks.
      </p>
      <input
        style={search}
        type="search"
        value={query}
        placeholder="Find a number or name"
        aria-label="Find a number or name"
        onChange={e => setQuery(e.target.value)}
      />
      {error && <p style={errorText}>{error}</p>}
      {entrants === null && !error && <p style={note}>Loading&hellip;</p>}
      {entrants?.length === 0 && <p style={note}>Nobody has joined yet.</p>}
      <ul style={list}>
        {shown.map(entrant => (
          <li key={entrant.userId} style={entrant.notSeen ? { ...row, ...notSeenRow } : row}>
            <button
              type="button"
              style={rowButton}
              onClick={() => setSelectedId(selectedId === entrant.userId ? null : entrant.userId)}
              aria-expanded={selectedId === entrant.userId}
            >
              <span style={number}>{label(entrant)}</span>
              <span style={rowMiddle}>
                {entrant.name && <span style={nameText}>{entrant.name}</span>}
                <span style={entrant.notSeen ? notSeenText : stateText}>{stateWords(entrant, now)}</span>
              </span>
              <span aria-hidden="true" style={chevron}>{selectedId === entrant.userId ? '▾' : '›'}</span>
            </button>
            {selectedId === entrant.userId && (
              <div style={detail}>
                {entrant.latitude !== null && entrant.longitude !== null
                  ? <LastPositionMap latitude={entrant.latitude} longitude={entrant.longitude} label={label(entrant)} />
                  : <p style={note}>No position since the group began.</p>}
                <button type="button" style={removeButton} onClick={() => void remove(entrant)}>
                  {entrant.raceNumber ? 'Remove and free the number' : 'Remove from the group'}
                </button>
              </div>
            )}
          </li>
        ))}
      </ul>
    </main>
  )
}

/** The race number, or the name the group sees them by. */
function label(entrant: Entrant): string {
  return entrant.raceNumber ?? entrant.displayName
}

/** A small map on the entrant's last position. */
function LastPositionMap({ latitude, longitude, label }: { latitude: number; longitude: number; label: string }) {
  const containerRef = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!containerRef.current) return
    const map = new MapLibreMap({ container: containerRef.current, style: OSM_STYLE, center: [longitude, latitude], zoom: 15 })
    new Marker({ color: '#D0282F' }).setLngLat([longitude, latitude]).addTo(map)
    return () => map.remove()
  }, [latitude, longitude])
  return <div ref={containerRef} style={mapBox} role="img" aria-label={`Last position of ${label}`} />
}

const NAVY = '#1F3350'

const page: CSSProperties = {
  maxWidth: 720, margin: '0 auto', padding: '20px 16px 48px', boxSizing: 'border-box', color: NAVY,
  fontFamily: '-apple-system, BlinkMacSystemFont, "SF Pro Text", system-ui, sans-serif',
}

const title: CSSProperties = { margin: 0, fontSize: 26, fontWeight: 800, overflowWrap: 'anywhere' }

const summary: CSSProperties = { margin: '6px 0 0', fontSize: 16 }

const note: CSSProperties = { margin: '10px 0 0', fontSize: 14, lineHeight: 1.45, color: '#4A5568' }

const search: CSSProperties = {
  width: '100%', boxSizing: 'border-box', marginTop: 14, padding: '12px 14px', fontSize: 17,
  border: '1px solid #c6c6c8', borderRadius: 10,
}

const errorText: CSSProperties = { margin: '10px 0 0', color: '#B91C1C', fontWeight: 600 }

const list: CSSProperties = { listStyle: 'none', margin: '12px 0 0', padding: 0 }

const row: CSSProperties = { borderBottom: '1px solid rgba(31,51,80,.15)' }

const notSeenRow: CSSProperties = { background: 'rgba(224,120,0,.12)' }

const rowButton: CSSProperties = {
  display: 'flex', alignItems: 'center', gap: 12, width: '100%', padding: '12px 8px', minHeight: 56,
  background: 'none', border: 'none', textAlign: 'left', cursor: 'pointer', color: 'inherit', font: 'inherit',
}

const number: CSSProperties = {
  minWidth: 72, fontFamily: '"Space Mono", ui-monospace, Menlo, monospace', fontWeight: 700, fontSize: 19,
}

const rowMiddle: CSSProperties = { flex: 1, display: 'flex', flexDirection: 'column', gap: 2 }

const nameText: CSSProperties = { fontSize: 15 }

const stateText: CSSProperties = { fontSize: 14, color: '#4A5568' }

const notSeenText: CSSProperties = { fontSize: 14, color: '#B35A00', fontWeight: 700 }

const chevron: CSSProperties = { fontSize: 18, color: '#4A5568' }

const detail: CSSProperties = { padding: '0 8px 14px' }

const mapBox: CSSProperties = { height: 240, borderRadius: 10, overflow: 'hidden' }

const primaryButton: CSSProperties = {
  marginTop: 16, padding: '12px 20px', fontSize: 16, fontWeight: 700, background: NAVY, color: '#fff', border: 'none',
  borderRadius: 10, cursor: 'pointer',
}

const removeButton: CSSProperties = {
  marginTop: 10, padding: '10px 14px', fontSize: 15, background: 'none', color: '#B91C1C',
  border: '1px solid #B91C1C', borderRadius: 10, cursor: 'pointer',
}
