import { useEffect, useMemo, useRef, useState, type CSSProperties } from 'react'
import type { MapLibreMap } from 'maplibre-gl'
import RunnerMap from './RunnerMap.tsx'
import ReplayControls from './ReplayControls.tsx'
import MapPlayButton from './MapPlayButton.tsx'
import SignInPanel from './SignInPanel.tsx'
import { signOut } from './auth.ts'
import { useSessionTimeline, type TimelineSource } from './useSessionTimeline.ts'
import { useRouteLayer } from './useRouteLayer.ts'
import { useWaypointLayer } from './useWaypointLayer.ts'
import { useSignalTrailLayer } from './useSignalTrailLayer.ts'
import { runnerColour } from './useRunnerMarkers.ts'
import { useAuthSession } from './useAuthSession.ts'
import { parseGpxCoordinates, parseGpxWaypoints, type GpxWaypoint } from './gpx.ts'
import { apiHeaders } from './apiHeaders.ts'
import { readAdminToken } from './adminToken.ts'

interface Props {
  serverUrl: string
  inviteCode: string
}

/** What GET /group-admin/{code}/recording/meta sends. */
interface ReplayInfo {
  name: string
  runStartTimestamp: string | null
  latestTimestamp: string | null
}

type Lookup = { status: 'loading' | 'not-found' | 'expired' | 'error' } | { status: 'ok'; info: ReplayInfo }

/**
 * The owner's replay of their group, at /group/replay/{inviteCode} (.ai/plans/group-admin.md, "Replay"): sign in, then
 * the session map's player with everyone who tracked while in the group. Anyone else is told their account can't watch,
 * and nothing about the group.
 * An admin signed in on /admin in this tab sees any group's replay without signing in here.
 */
export default function GroupReplayPage({ serverUrl, inviteCode }: Props) {
  const session = useAuthSession()
  const [signInOpen, setSignInOpen] = useState(false)
  const [lookup, setLookup] = useState<Lookup>({ status: 'loading' })
  const base = `${serverUrl}/group-admin/${encodeURIComponent(inviteCode)}`
  const [adminToken, setAdminToken] = useState(() => readAdminToken() || null)
  const signedIn = adminToken !== null || session !== null

  // Who is asking decides everything: look the group up whenever the sign-in changes.
  useEffect(() => {
    setLookup({ status: 'loading' })
    if (!signedIn) return
    let cancelled = false
    fetch(`${base}/recording/meta`, { headers: replayHeaders(adminToken) })
      .then(async res => {
        // A stale admin token: carry on as whoever is signed in.
        if (res.status === 401 && adminToken) {
          if (!cancelled) setAdminToken(null)
          return
        }
        const next: Lookup = res.ok ? { status: 'ok', info: await res.json() as ReplayInfo }
          : { status: res.status === 404 ? 'not-found' : res.status === 401 ? 'expired' : 'error' }
        if (!cancelled) setLookup(next)
      })
      .catch(() => { if (!cancelled) setLookup({ status: 'error' }) })
    return () => { cancelled = true }
  }, [base, adminToken, session?.accessToken]) // eslint-disable-line react-hooks/exhaustive-deps

  if (signedIn && lookup.status === 'ok' && lookup.info.runStartTimestamp) {
    return <Replay key={adminToken ?? session?.accessToken} serverUrl={serverUrl} inviteCode={inviteCode} name={lookup.info.name} adminToken={adminToken} />
  }

  const signInAgain = () => {
    void signOut(serverUrl)
    setSignInOpen(true)
  }

  let title = 'Replay your group'
  let lines: string[] = []
  let action: { label: string; onClick: () => void } | null = null
  if (!signedIn) {
    lines = [
      'Watch everyone in your group move around the map, from start to finish.',
      'Only the account that made the group can watch. Use the same username or email, and password, as in the DotWatcher app.',
    ]
    action = { label: 'Sign in to watch', onClick: () => setSignInOpen(true) }
  } else if (lookup.status === 'loading') {
    lines = ['Loading…']
  } else if (lookup.status === 'error') {
    title = 'Couldn’t load the replay'
    lines = ['Check your connection, then reload the page.']
  } else if (lookup.status === 'expired') {
    title = 'Sign in again'
    lines = ['Your sign-in has run out.']
    action = { label: 'Sign in', onClick: signInAgain }
  } else if (lookup.status === 'not-found') {
    if (adminToken) {
      title = 'No group has this code'
      lines = ['Check the link. A finished group is deleted after a few days.']
    } else {
      title = 'This account can’t watch this replay'
      lines = [`You’re signed in as ${session?.user.username}. Sign in with the account that made the group, and check the link.`]
      action = { label: 'Use another account', onClick: signInAgain }
    }
  } else {
    title = lookup.info.name
    lines = ['There’s nothing to replay. Either nobody tracked while in this group, or the positions have been deleted.']
  }

  return (
    <main style={page}>
      <style>{fonts}</style>
      <div style={column}>
        <div style={sign}>
          <h1 style={signTitle}>{title}</h1>
        </div>
        <div role="status">
          {lines.map(line => <p key={line} style={text}>{line}</p>)}
        </div>
        {action && <button type="button" style={button} onClick={action.onClick}>{action.label}</button>}
        <p style={note}>Positions are deleted after 7 days, so watch soon after your event.</p>
      </div>
      {signInOpen && <SignInPanel serverUrl={serverUrl} signInOnly onClose={() => setSignInOpen(false)} />}
    </main>
  )
}

function replayHeaders(adminToken: string | null): Record<string, string> {
  return adminToken ? apiHeaders(adminToken, 'web-admin') : apiHeaders()
}

function Replay({ serverUrl, inviteCode, name, adminToken }: Props & { name: string; adminToken: string | null }) {
  const mapRef = useRef<MapLibreMap | null>(null)
  const recordingBase = `${serverUrl}/group-admin/${encodeURIComponent(inviteCode)}`
  const source = useMemo<TimelineSource>(
    () => ({ recordingBase, liveUrl: null, headers: replayHeaders(adminToken) }),
    [recordingBase, adminToken],
  )
  const timeline = useSessionTimeline(source)

  const [route, setRoute] = useState<[number, number][] | null>(null)
  const [waypoints, setWaypoints] = useState<GpxWaypoint[] | null>(null)
  useEffect(() => {
    let cancelled = false
    fetch(`${serverUrl}/session-invites/${encodeURIComponent(inviteCode)}/route`, { headers: apiHeaders() })
      .then(async res => {
        if (!res.ok) return
        const gpx = await res.text()
        const coordinates = parseGpxCoordinates(gpx)
        if (cancelled) return
        setRoute(coordinates)
        setWaypoints(parseGpxWaypoints(gpx))
      })
      .catch(() => undefined)
    return () => { cancelled = true }
  }, [serverUrl, inviteCode])
  useRouteLayer(mapRef, route, timeline.runStartMs === null)
  useWaypointLayer(mapRef, waypoints)

  // A trace per person, switched on beside their name in the legend: every position they sent up to the
  // playhead, in their colour, with satellite badges and a red X where a satellite read probably failed.
  const [traced, setTraced] = useState<Set<string>>(new Set())
  const toggleTrace = (name: string) => setTraced(prev => {
    const next = new Set(prev)
    if (!next.delete(name)) next.add(name)
    return next
  })
  const tracePositions = useMemo(
    () => traced.size > 0
      ? timeline.allPositions.filter(p => traced.has(p.runnerName) && Date.parse(p.timestamp) <= timeline.virtualNowMs)
      : null,
    [traced, timeline.allPositions, timeline.virtualNowMs],
  )
  useSignalTrailLayer(mapRef, tracePositions, runnerColour)

  return (
    <RunnerMap
      mapRef={mapRef}
      data={timeline}
      trails={{ runners: traced, toggle: toggleTrace, hint: 'every position sent so far' }}
    >
      <div style={title}>{name} · replay</div>
      {timeline.runStartMs !== null && (
        <>
          <ReplayControls timeline={timeline} />
          {!timeline.playing && <MapPlayButton onPlay={timeline.play} />}
        </>
      )}
    </RunnerMap>
  )
}

// The join page's sign look (DESIGN.md, web): cream ground, navy sign with an orange band, Space Mono title.
const NAVY = '#1F3350'
const SAND = '#F2EFE4'
const ORANGE = '#F28C28'
const CREAM = '#F6F1E4'

const fonts = `
@font-face { font-family: "Space Mono"; font-weight: 700; font-display: swap; src: url("/landing/fonts/space-mono-700-latin.woff2") format("woff2"); }
`

const page: CSSProperties = {
  minHeight: '100%',
  boxSizing: 'border-box',
  background: CREAM,
  color: NAVY,
  padding: '32px 16px',
  fontFamily: '-apple-system, BlinkMacSystemFont, "SF Pro Text", system-ui, sans-serif',
}

const column: CSSProperties = { maxWidth: 440, margin: '0 auto' }

const sign: CSSProperties = {
  background: NAVY,
  color: SAND,
  borderTop: `12px solid ${ORANGE}`,
  padding: '22px 22px 20px',
}

const signTitle: CSSProperties = {
  margin: 0,
  fontFamily: '"Space Mono", ui-monospace, Menlo, monospace',
  fontWeight: 700,
  fontSize: 28,
  lineHeight: 1.1,
  letterSpacing: '-0.03em',
  overflowWrap: 'anywhere',
}

const text: CSSProperties = { margin: '20px 0 0', fontSize: 17, lineHeight: 1.45 }

const button: CSSProperties = {
  display: 'block',
  width: '100%',
  marginTop: 24,
  padding: '14px 0',
  background: NAVY,
  color: SAND,
  border: 0,
  fontFamily: 'inherit',
  fontWeight: 700,
  fontSize: 17,
  cursor: 'pointer',
}

const note: CSSProperties = {
  margin: '24px 0 0',
  paddingTop: 16,
  borderTop: '1px solid rgba(31,51,80,.18)',
  fontSize: 14,
  lineHeight: 1.45,
}

const title: CSSProperties = {
  position: 'absolute',
  top: 10,
  left: '50%',
  transform: 'translateX(-50%)',
  zIndex: 8,
  maxWidth: 'calc(100vw - 120px)',
  overflow: 'hidden',
  textOverflow: 'ellipsis',
  whiteSpace: 'nowrap',
  background: '#fff',
  borderRadius: 6,
  boxShadow: '0 0 0 2px rgba(0,0,0,0.1)',
  padding: '6px 12px',
  fontFamily: 'system-ui, sans-serif',
  fontSize: '0.9rem',
  color: '#1e293b',
}
