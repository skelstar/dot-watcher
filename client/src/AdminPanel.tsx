import { useEffect, useLayoutEffect, useRef, useState, type FormEvent, Fragment } from 'react'
import { apiHeaders } from './apiHeaders'
import LoadRouteButton from './LoadRouteButton.tsx'
import ActivityTab from './ActivityTab.tsx'
import GroupsTab from './GroupsTab.tsx'
import BotsTab from './BotsTab.tsx'
import CrewTab from './CrewTab.tsx'
import EmailTab from './EmailTab.tsx'
import { BEARER_TOKEN_KEY, readAdminToken } from './adminToken.ts'
import { withFeature } from './featureGrants.ts'

interface AdminUser {
  id: string
  username: string
  displayName: string
  createdAt: string
  // Features granted to this account (PUT /admin/users/{id}/features); absent from an older server.
  features?: string[]
  // Last authenticated request or sign-in; null if not seen since the server started tracking it
  // (and absent from an older server).
  lastSeenAt?: string | null
  // Whether the account has a confirmed email address, so it can reset its password (absent from an older server).
  emailConfirmed?: boolean
}

type UserSortKey = 'username' | 'displayName' | 'createdAt' | 'lastSeenAt'
type SortDir = 'asc' | 'desc'
const USER_COLUMNS: { key: UserSortKey; label: string }[] = [
  { key: 'username', label: 'Username' },
  { key: 'displayName', label: 'Display name' },
  { key: 'lastSeenAt', label: 'Last seen' },
  { key: 'createdAt', label: 'Created' },
]

// Text sorts case-insensitively, dates by time. A missing value sorts last either way.
function sortUsers(users: AdminUser[], key: UserSortKey, dir: SortDir): AdminUser[] {
  const sign = dir === 'asc' ? 1 : -1
  return [...users].sort((a, b) => {
    const av = a[key] ?? ''
    const bv = b[key] ?? ''
    if (!av || !bv) return av ? -1 : bv ? 1 : 0
    const isDate = key === 'createdAt' || key === 'lastSeenAt'
    const c = isDate ? Date.parse(av) - Date.parse(bv) : av.localeCompare(bv, undefined, { sensitivity: 'base' })
    return c * sign
  })
}

function formatDate(timestamp: string) {
  return new Date(timestamp).toLocaleString(undefined, { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' })
}

interface AdminSession {
  sessionId: string
  sessionName: string
  inviteCode: string
  ownerUsername: string
  memberCount: number
  createdAt: string
}

interface AdminMemberStats {
  displayName: string
  role: string
  positionCount: number
  lastPositionAt: string | null
}

// A casual ("Go") run (server: GET /admin/casual/runs). Position bounds are on the phone's clock.
interface AdminCasualRun {
  runId: string
  userId: string
  username: string
  displayName: string
  startedAt: string
  endedAt: string | null
  stoppedByUser: boolean
  positionCount: number
  firstPositionAt: string | null
  lastPositionAt: string | null
}

type MemberStatsState = AdminMemberStats[] | 'loading' | { error: string }

// Owns imported demo sessions (see handleImportSubmit's default owner); excluded from bulk
// deletion so importing doesn't leave the account orphaned mid-list.
// System accounts that can't be selected for deletion: the demo runner, and the owner of the casual
// session (deleting it would delete the session; the server refuses too).
const PROTECTED_USERNAMES = new Set(['dw-demo', 'dw-casual'])

// Features an account can be granted (server: GET/PUT /admin/features).
type FeatureSwitch = { feature: string; enabled: boolean }
const FEATURE_LABELS: Record<string, string> = {
  'tile-edit': 'Tile editing',
  'map-pins': 'Map pins',
  'see-bots': 'See bots',
  'guest-join': 'Join without an account',
  'sso': 'Sign in with Apple and Google',
}
// Switches for everyone that are never granted per account, and start off: a guest, or someone signing in, has no account yet.
const SWITCH_ONLY = new Set(['guest-join', 'sso'])

type AdminTab = 'users' | 'sessions' | 'groups' | 'bots' | 'crew' | 'go' | 'activity' | 'email' | 'palette'
const TABS: { id: AdminTab; label: string }[] = [
  { id: 'users', label: 'Users 👨🏻‍🦲' },
  { id: 'sessions', label: 'Sessions' },
  { id: 'groups', label: 'Groups' },
  { id: 'bots', label: 'Bots 🤖' },
  { id: 'crew', label: 'Crew ' },
  { id: 'go', label: 'Go runs' },
  { id: 'activity', label: 'Activity' },
  { id: 'email', label: 'Email' },
  { id: 'palette', label: 'Palette' },
]

const APP_VERSION = import.meta.env.VITE_APP_VERSION ?? 'v-local'
// Matches the simulator's own VITE_CLIENT_URL convention (tools/simulator/.env.example) —
// each tool points at the other's default local port unless overridden.
const SIMULATOR_URL = import.meta.env.VITE_SIMULATOR_URL ?? 'http://localhost:5174'

export default function AdminPanel({ serverUrl }: { serverUrl: string }) {
  const [token, setToken] = useState(readAdminToken)
  const [tokenInput, setTokenInput] = useState(token)
  const [users, setUsers] = useState<AdminUser[]>([])
  const [sessions, setSessions] = useState<AdminSession[]>([])
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)
  const [expandedSessionId, setExpandedSessionId] = useState<string | null>(null)
  const [memberStats, setMemberStats] = useState<Record<string, MemberStatsState>>({})
  const [uploadingRouteId, setUploadingRouteId] = useState<string | null>(null)
  const [exportingRecordsId, setExportingRecordsId] = useState<string | null>(null)
  const [selectedUserIds, setSelectedUserIds] = useState<Set<string>>(new Set())
  const [selectedSessionIds, setSelectedSessionIds] = useState<Set<string>>(new Set())
  const [bulkDeletingUsers, setBulkDeletingUsers] = useState(false)
  const [bulkDeletingSessions, setBulkDeletingSessions] = useState(false)
  const [showImportForm, setShowImportForm] = useState(false)
  const [importSessionName, setImportSessionName] = useState('')
  const [importOwnerName, setImportOwnerName] = useState('dw-demo')
  const [importFile, setImportFile] = useState<File | null>(null)
  const [importing, setImporting] = useState(false)
  // Session IDs with a saved recording (GET /sessions), for the Recording column and merge targets.
  const [recordedSessionIds, setRecordedSessionIds] = useState<Set<string>>(new Set())
  const [sessionActionId, setSessionActionId] = useState<string | null>(null)
  const [logLines, setLogLines] = useState<string[] | null>(null)
  const [logBusy, setLogBusy] = useState(false)
  const [featureSwitches, setFeatureSwitches] = useState<FeatureSwitch[]>([])
  const [switchesUnavailable, setSwitchesUnavailable] = useState(false)
  const [switchBusy, setSwitchBusy] = useState<string | null>(null)
  // The account whose granted features are being saved, so its chips wait for the answer.
  const [grantBusy, setGrantBusy] = useState<string | null>(null)
  const [tab, setTab] = useState<AdminTab>('users')
  const [userSort, setUserSort] = useState<{ key: UserSortKey; dir: SortDir }>({ key: 'lastSeenAt', dir: 'desc' })
  // null until loaded; 'unsupported' on a server without GET /admin/casual/runs.
  const [goRuns, setGoRuns] = useState<AdminCasualRun[] | 'unsupported' | null>(null)
  const playgroundRef = useRef<HTMLIFrameElement>(null)

  // Hands the playground the server address and admin token so its Library panel can use the palette API.
  // Same-origin postMessage, so the token is never put in the frame's URL.
  function sendPlaygroundContext() {
    playgroundRef.current?.contentWindow?.postMessage({ type: 'dw-admin', serverUrl, token }, window.location.origin)
  }
  useEffect(() => {
    if (tab === 'palette') sendPlaygroundContext()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [tab, token, serverUrl])

  // The playground is a frame as tall as its content, so it can't tell when this page scrolls. Tell it where the
  // frame sits in the window, so it can keep the phone preview in view (wide layouts only; it decides).
  useEffect(() => {
    if (tab !== 'palette') return
    const send = () => {
      const f = playgroundRef.current
      if (!f) return
      f.contentWindow?.postMessage(
        { type: 'dw-viewport', top: f.getBoundingClientRect().top, height: window.innerHeight },
        window.location.origin,
      )
    }
    // Capture, so it works whichever element ends up scrolling (the admin page lets the root scroll).
    window.addEventListener('scroll', send, { passive: true, capture: true })
    window.addEventListener('resize', send)
    send()
    return () => {
      window.removeEventListener('scroll', send, { capture: true })
      window.removeEventListener('resize', send)
    }
  }, [tab])

  useLayoutEffect(() => {
    const root = document.getElementById('root')
    const prev = { html: document.documentElement.style.overflow, body: document.body.style.overflow, root: root?.style.overflow ?? '' }
    document.documentElement.style.overflow = 'auto'
    document.body.style.overflow = 'auto'
    if (root) { root.style.overflow = 'auto'; root.style.height = 'auto' }
    return () => {
      document.documentElement.style.overflow = prev.html
      document.body.style.overflow = prev.body
      if (root) { root.style.overflow = prev.root; root.style.height = '' }
    }
  }, [])

  async function loadAll(bearerToken: string) {
    setLoading(true)
    setError(null)
    try {
      const headers = apiHeaders(bearerToken, 'web-admin')
      const [usersRes, sessionsRes, recordedRes, switchesRes] = await Promise.all([
        fetch(`${serverUrl}/admin/users`, { headers }),
        fetch(`${serverUrl}/admin/sessions`, { headers }),
        fetch(`${serverUrl}/sessions`, { headers }),
        fetch(`${serverUrl}/admin/features`, { headers }),
      ])
      if (usersRes.status === 401 || sessionsRes.status === 401 || recordedRes.status === 401) {
        setError('Invalid bearer token.')
        return
      }
      if (!usersRes.ok || !sessionsRes.ok || !recordedRes.ok) {
        setError('Failed to load data.')
        return
      }
      setUsers(await usersRes.json() as AdminUser[])
      // Absent on an older server, which is said in the Features section rather than hiding it.
      setSwitchesUnavailable(!switchesRes.ok)
      setFeatureSwitches(switchesRes.ok ? await switchesRes.json() as FeatureSwitch[] : [])
      setSessions(await sessionsRes.json() as AdminSession[])
      setRecordedSessionIds(new Set(await recordedRes.json() as string[]))
      void loadGoRuns(bearerToken)
      setSelectedUserIds(new Set())
      setSelectedSessionIds(new Set())
    } catch {
      setError('Network error.')
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => {
    if (token) void loadAll(token)
  }, [])

  async function loadGoRuns(bearerToken: string) {
    try {
      const r = await fetch(`${serverUrl}/admin/casual/runs`, { headers: apiHeaders(bearerToken, 'web-admin') })
      setGoRuns(r.ok ? await r.json() as AdminCasualRun[] : 'unsupported')
    } catch {
      setGoRuns('unsupported')
    }
  }

  function handleTokenSubmit(event: FormEvent) {
    event.preventDefault()
    const t = tokenInput.trim()
    sessionStorage.setItem(BEARER_TOKEN_KEY, t)
    setToken(t)
    void loadAll(t)
  }

  function toggleUserSelected(id: string) {
    setSelectedUserIds(prev => {
      const next = new Set(prev)
      if (next.has(id)) next.delete(id); else next.add(id)
      return next
    })
  }

  function toggleAllUsersSelected() {
    const selectableIds = users.filter(u => !PROTECTED_USERNAMES.has(u.username)).map(u => u.id)
    setSelectedUserIds(prev => prev.size === selectableIds.length ? new Set() : new Set(selectableIds))
  }

  function toggleSessionSelected(id: string) {
    setSelectedSessionIds(prev => {
      const next = new Set(prev)
      if (next.has(id)) next.delete(id); else next.add(id)
      return next
    })
  }

  function toggleAllSessionsSelected() {
    setSelectedSessionIds(prev => prev.size === sessions.length ? new Set() : new Set(sessions.map(s => s.sessionId)))
  }

  async function handleToggleSwitch(sw: FeatureSwitch) {
    setSwitchBusy(sw.feature)
    setError(null)
    try {
      const r = await fetch(`${serverUrl}/admin/features/${sw.feature}`, {
        method: 'PUT',
        headers: { ...apiHeaders(token, 'web-admin'), 'Content-Type': 'application/json' },
        body: JSON.stringify({ enabled: !sw.enabled }),
      })
      if (!r.ok) {
        setError(`Failed to update ${sw.feature} (HTTP ${r.status}).`)
        return
      }
      const saved = await r.json() as FeatureSwitch
      setFeatureSwitches(prev => prev.map(x => x.feature === saved.feature ? saved : x))
    } catch {
      setError('Network error.')
    } finally {
      setSwitchBusy(null)
    }
  }

  async function handleToggleGrant(user: AdminUser, feature: string) {
    const granted = user.features ?? []
    const next = withFeature(granted, feature, !granted.includes(feature))
    setGrantBusy(user.id)
    setError(null)
    try {
      const r = await fetch(`${serverUrl}/admin/users/${user.id}/features`, {
        method: 'PUT',
        headers: { ...apiHeaders(token, 'web-admin'), 'Content-Type': 'application/json' },
        body: JSON.stringify({ features: next }),
      })
      if (!r.ok) {
        setError(`Failed to update ${user.username}'s features (HTTP ${r.status}).`)
        return
      }
      const saved = await r.json() as string[]
      setUsers(prev => prev.map(u => u.id === user.id ? { ...u, features: saved } : u))
    } catch {
      setError('Network error.')
    } finally {
      setGrantBusy(null)
    }
  }

  async function handleBulkDeleteUsers() {
    const ids = Array.from(selectedUserIds)
    if (ids.length === 0) return
    if (!window.confirm(`Delete ${ids.length} user${ids.length !== 1 ? 's' : ''}? This removes their accounts, sessions, and all location data. This cannot be undone.`)) return
    setBulkDeletingUsers(true)
    try {
      const results = await Promise.all(ids.map(id =>
        fetch(`${serverUrl}/admin/users/${id}`, { method: 'DELETE', headers: apiHeaders(token, 'web-admin') })
          .then(r => ({ id, ok: r.ok }))
          .catch(() => ({ id, ok: false }))
      ))
      const succeeded = new Set(results.filter(r => r.ok).map(r => r.id))
      setUsers(prev => prev.filter(u => !succeeded.has(u.id)))
      setSelectedUserIds(prev => new Set(Array.from(prev).filter(id => !succeeded.has(id))))
      if (succeeded.size < ids.length) setError(`${ids.length - succeeded.size} user delete(s) failed.`)
    } finally {
      setBulkDeletingUsers(false)
    }
  }

  async function handleBulkDeleteSessions() {
    const ids = Array.from(selectedSessionIds)
    if (ids.length === 0) return
    if (!window.confirm(`Delete ${ids.length} session${ids.length !== 1 ? 's' : ''}? This removes all members and location data. This cannot be undone.`)) return
    setBulkDeletingSessions(true)
    try {
      const results = await Promise.all(ids.map(id =>
        fetch(`${serverUrl}/admin/sessions/${id}`, { method: 'DELETE', headers: apiHeaders(token, 'web-admin') })
          .then(r => ({ id, ok: r.ok }))
          .catch(() => ({ id, ok: false }))
      ))
      const succeeded = new Set(results.filter(r => r.ok).map(r => r.id))
      setSessions(prev => prev.filter(s => !succeeded.has(s.sessionId)))
      setSelectedSessionIds(prev => new Set(Array.from(prev).filter(id => !succeeded.has(id))))
      if (succeeded.has(expandedSessionId ?? '')) setExpandedSessionId(null)
      if (succeeded.size < ids.length) setError(`${ids.length - succeeded.size} session delete(s) failed.`)
    } finally {
      setBulkDeletingSessions(false)
    }
  }

  async function loadMemberStats(sessionId: string) {
    setMemberStats(prev => ({ ...prev, [sessionId]: 'loading' }))
    try {
      const r = await fetch(`${serverUrl}/admin/sessions/${sessionId}/member-stats`, {
        headers: apiHeaders(token, 'web-admin'),
      })
      if (!r.ok) {
        setMemberStats(prev => ({ ...prev, [sessionId]: { error: `HTTP ${r.status}` } }))
        return
      }
      const stats = await r.json() as AdminMemberStats[]
      setMemberStats(prev => ({ ...prev, [sessionId]: stats }))
    } catch (e) {
      setMemberStats(prev => ({ ...prev, [sessionId]: { error: String(e) } }))
    }
  }

  async function handleSessionRowClick(session: AdminSession) {
    if (expandedSessionId === session.sessionId) {
      setExpandedSessionId(null)
      return
    }
    setExpandedSessionId(session.sessionId)
    await loadMemberStats(session.sessionId)
  }

  // Fetched with the bearer token (unlike the plain map link) because /records/export requires
  // auth, so the download has to go through fetch + a Blob rather than a plain <a href>.
  async function handleExportRecords(e: React.MouseEvent, sessionId: string, inviteCode: string) {
    e.stopPropagation()
    setExportingRecordsId(sessionId)
    try {
      const r = await fetch(`${serverUrl}/admin/sessions/${sessionId}/records/export`, {
        headers: apiHeaders(token, 'web-admin'),
      })
      if (!r.ok) {
        setError(`Failed to export records (HTTP ${r.status}).`)
        return
      }
      const ndjson = await r.text()
      const blob = new Blob([ndjson], { type: 'application/x-ndjson' })
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = `${inviteCode}-records.ndjson`
      a.click()
      URL.revokeObjectURL(url)
    } catch {
      setError('Network error.')
    } finally {
      setExportingRecordsId(null)
    }
  }

  // POST /sessions/{id}/route accepts the admin bearer token as well as a session owner's user
  // token, so route uploads live here now that the map itself is invite-code-only.
  async function handleUploadRoute(sessionId: string, file: File) {
    setUploadingRouteId(sessionId)
    setError(null)
    try {
      const gpx = await file.text()
      const r = await fetch(`${serverUrl}/sessions/${sessionId}/route`, {
        method: 'POST',
        headers: apiHeaders(token, 'web-admin'),
        body: gpx,
      })
      if (!r.ok) setError(`Failed to upload route (HTTP ${r.status}).`)
    } catch {
      setError('Network error.')
    } finally {
      setUploadingRouteId(null)
    }
  }

  // A Go run's positions. One response holds at most 20,000 rows (X-Truncated), so a longer run is fetched in
  // parts, each starting at the last row of the one before.
  async function handleDownloadGoRun(runId: string, displayName: string) {
    setError(null)
    try {
      const lines = new Set<string>()
      let since: string | null = null
      for (;;) {
        const query: string = since ? `?since=${encodeURIComponent(since)}` : ''
        const r: Response = await fetch(`${serverUrl}/admin/casual/runs/${encodeURIComponent(runId)}/recording${query}`, {
          headers: apiHeaders(token, 'web-admin'),
        })
        if (!r.ok) {
          setError(`Failed to download run (HTTP ${r.status}).`)
          return
        }
        const part = (await r.text()).split('\n').filter(Boolean)
        const before = lines.size
        part.forEach(line => lines.add(line))
        if (r.headers.get('X-Truncated') !== 'true' || lines.size === before) break
        since = (JSON.parse(part[part.length - 1]) as { timestamp: string }).timestamp
      }
      const blob = new Blob([[...lines].join('\n')], { type: 'application/x-ndjson' })
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = `go-${displayName.replace(/[^\w-]+/g, '_')}-${runId.slice(0, 8)}.ndjson`
      a.click()
      URL.revokeObjectURL(url)
    } catch {
      setError('Network error.')
    }
  }

  // The replay view of the recording (latest run only, run-gap trimmed), unlike Export records'
  // raw dump of every row; comparing the two shows what the replay is leaving out.
  async function handleDownloadReplay(sessionId: string, inviteCode: string) {
    setSessionActionId(sessionId)
    setError(null)
    try {
      const r = await fetch(`${serverUrl}/sessions/${sessionId}/recording`, {
        headers: apiHeaders(token, 'web-admin'),
      })
      if (!r.ok) {
        setError(`Failed to download replay (HTTP ${r.status}).`)
        return
      }
      const blob = new Blob([await r.text()], { type: 'application/x-ndjson' })
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = `${inviteCode}-replay.ndjson`
      a.click()
      URL.revokeObjectURL(url)
    } catch {
      setError('Network error.')
    } finally {
      setSessionActionId(null)
    }
  }

  // Clears the in-memory live positions only; the saved recording is untouched.
  async function handleClearLive(session: AdminSession) {
    if (!window.confirm(`Clear live positions for ${session.sessionName}? The saved recording is kept.`)) return
    setSessionActionId(session.sessionId)
    setError(null)
    try {
      const r = await fetch(`${serverUrl}/sessions/${session.sessionId}`, {
        method: 'DELETE',
        headers: apiHeaders(token, 'web-admin'),
      })
      if (!r.ok) setError(`Failed to clear live positions (HTTP ${r.status}).`)
    } catch {
      setError('Network error.')
    } finally {
      setSessionActionId(null)
    }
  }

  // Moves this session's recorded rows into the target session; the source recording is removed.
  async function handleMergeInto(source: AdminSession, targetId: string) {
    const target = sessions.find(s => s.sessionId === targetId)
    if (!target) return
    if (!window.confirm(`Merge ${source.sessionName}'s recording into ${target.sessionName}? ${source.sessionName}'s recording will be removed. This cannot be undone.`)) return
    setSessionActionId(source.sessionId)
    setError(null)
    try {
      const r = await fetch(`${serverUrl}/sessions/${targetId}/merge-from/${source.sessionId}`, {
        method: 'POST',
        headers: apiHeaders(token, 'web-admin'),
      })
      if (!r.ok) {
        const body = await r.json().catch(() => null) as { error?: string } | null
        setError(body?.error ?? `Failed to merge (HTTP ${r.status}).`)
        return
      }
      await loadAll(token)
      await loadMemberStats(source.sessionId)
    } catch {
      setError('Network error.')
    } finally {
      setSessionActionId(null)
    }
  }

  async function handleLoadLog() {
    setLogBusy(true)
    setError(null)
    try {
      const r = await fetch(`${serverUrl}/log`, { headers: apiHeaders(token, 'web-admin') })
      if (!r.ok) {
        setError(`Failed to load log (HTTP ${r.status}).`)
        return
      }
      setLogLines(await r.json() as string[])
    } catch {
      setError('Network error.')
    } finally {
      setLogBusy(false)
    }
  }

  async function handleClearLog() {
    if (!window.confirm('Clear the server log buffer?')) return
    setLogBusy(true)
    setError(null)
    try {
      const r = await fetch(`${serverUrl}/log`, { method: 'DELETE', headers: apiHeaders(token, 'web-admin') })
      if (!r.ok) {
        setError(`Failed to clear log (HTTP ${r.status}).`)
        return
      }
      setLogLines([])
    } catch {
      setError('Network error.')
    } finally {
      setLogBusy(false)
    }
  }

  // Imports an NDJSON recording as a brand-new session, owned by an existing account (POST
  // /admin/sessions, which looks the owner up by username) rather than a throwaway one — so
  // imports land on a known, reusable account (dw-demo by default) instead of scattering one-off
  // owner accounts across the Users list.
  async function handleImportSubmit(e: FormEvent) {
    e.preventDefault()
    if (!importFile) {
      setError('Choose an NDJSON file to import.')
      return
    }
    const sessionName = importSessionName.trim().toUpperCase()
    if (!/^[A-Z0-9_-]{4,8}$/.test(sessionName)) {
      setError('Session name must be 4-8 letters, numbers, dashes, or underscores.')
      return
    }
    const ownerUsername = importOwnerName.trim() || 'dw-demo'

    setImporting(true)
    setError(null)
    try {
      const ndjson = await importFile.text()
      if (!ndjson.trim()) {
        setError('The selected file is empty.')
        return
      }

      const sessionRes = await fetch(`${serverUrl}/admin/sessions`, {
        method: 'POST',
        headers: { ...apiHeaders(token, 'web-admin'), 'Content-Type': 'application/json' },
        body: JSON.stringify({ ownerUsername, sessionName }),
      })
      if (!sessionRes.ok) {
        const body = await sessionRes.json().catch(() => null) as { error?: string } | null
        if (sessionRes.status === 404) {
          setError(
            `Owner "${ownerUsername}" not found.\n`
            + (ownerUsername === 'dw-demo'
              ? 'Tip: "dw-demo" is normally created automatically when the server starts — try restarting it, or register a user with that username first.'
              : 'Tip: register a user with that username first, or leave the owner field as "dw-demo" (created automatically when the server starts).')
          )
        } else {
          setError(body?.error ?? `Failed to create session (HTTP ${sessionRes.status}).`)
        }
        return
      }
      const { sessionId } = await sessionRes.json() as { sessionId: string }

      const uploadRes = await fetch(`${serverUrl}/sessions/${sessionId}/recording`, {
        method: 'POST',
        headers: apiHeaders(token, 'web-admin'),
        body: ndjson,
      })
      if (!uploadRes.ok) {
        setError(`Session created, but the recording upload failed (HTTP ${uploadRes.status}).`)
        return
      }

      setShowImportForm(false)
      setImportSessionName('')
      setImportOwnerName('dw-demo')
      setImportFile(null)
      await loadAll(token)
    } catch {
      setError('Network error.')
    } finally {
      setImporting(false)
    }
  }

  function timeAgo(timestamp: string) {
    try {
      const mins = Math.floor((Date.now() - new Date(timestamp).getTime()) / 60000)
      if (mins < 1) return 'just now'
      if (mins === 1) return '1 min ago'
      if (mins < 60) return `${mins} mins ago`
      const hrs = Math.floor(mins / 60)
      if (hrs === 1) return '1 hr ago'
      if (hrs < 24) return `${hrs} hrs ago`
      return `${Math.floor(hrs / 24)}d ago`
    } catch { return timestamp }
  }

  return (
    <div style={tab === 'palette' ? { ...page, maxWidth: 1200 } : page}>
      <h1 style={heading}>Admin</h1>
      <p style={versionText}>{APP_VERSION}</p>
      {/* Dev-only: import.meta.env.DEV is false in the built app, so this never appears on the
          deployed staging/production admin page, where no simulator is running to link to. */}
      {import.meta.env.DEV && (
        <a href={SIMULATOR_URL} target="_blank" rel="noopener noreferrer" style={simulatorLink}>
          🧪 Open simulator
        </a>
      )}

      {!token && (
        <form onSubmit={handleTokenSubmit} style={tokenForm}>
          <input
            style={tokenInput_}
            value={tokenInput}
            onChange={e => setTokenInput(e.target.value)}
            placeholder="Bearer token"
            type="password"
          />
          <button style={primaryBtn} type="submit">Sign in</button>
        </form>
      )}

      {token && (
        <div style={toolbar}>
          <button style={secondaryBtn} onClick={() => void loadAll(token)} disabled={loading}>
            {loading ? 'Loading…' : 'Refresh'}
          </button>
          <button style={secondaryBtn} onClick={() => {
            sessionStorage.removeItem(BEARER_TOKEN_KEY)
            setToken('')
            setTokenInput('')
            setUsers([])
            setGoRuns(null)
          }}>
            Sign out
          </button>
        </div>
      )}

      {error && <p style={errorText}>{error}</p>}

      <div style={tabBar} role="tablist">
        {TABS.map(t => (
          <button
            key={t.id}
            role="tab"
            aria-selected={tab === t.id}
            style={tab === t.id ? tabBtnActive : tabBtn}
            onClick={() => setTab(t.id)}
          >
            {t.label}
          </button>
        ))}
      </div>

      {tab === 'users' && token && (
        <>
          <h2 style={subheadingNoMargin}>Features</h2>
          <p style={featuresNote}>Features still being tested. Everything else is on for every account.</p>
          <p style={featuresNote}>
            Switched on here doesn't give it to anyone: an account also needs the feature granted, in the Features
            column below (or listed in the server's <code>Features:EnabledForAll</code> config, which isn't shown here).
          </p>
          {switchesUnavailable && <p style={errorText}>This server doesn't support feature switches yet.</p>}
          <table style={{ ...table, marginBottom: 24 }}>
            <tbody>
              {featureSwitches.map(sw => (
                <tr key={sw.feature}>
                  <td style={td}>{FEATURE_LABELS[sw.feature] ?? sw.feature}</td>
                  <td style={td}>
                    {sw.enabled ? 'On' : 'Off for everyone'}
                    {SWITCH_ONLY.has(sw.feature) && ' (needs no grant; groups take guests in the Groups tab)'}
                  </td>
                  <td style={td}>
                    <button
                      style={sw.enabled ? deleteBtn : secondaryBtn}
                      onClick={() => void handleToggleSwitch(sw)}
                      disabled={switchBusy === sw.feature}
                    >
                      {sw.enabled ? 'Switch off' : 'Switch on'}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}

      {tab === 'users' && (<>
      <div style={subheadingRow}>
        <h2 style={subheadingNoMargin}>Users</h2>
        {selectedUserIds.size > 0 && (
          <button
            style={deleteBtn}
            onClick={() => void handleBulkDeleteUsers()}
            disabled={bulkDeletingUsers}
          >
            {bulkDeletingUsers ? '…' : `Delete selected (${selectedUserIds.size})`}
          </button>
        )}
      </div>
      {users.length > 0 && (
        <table style={table}>
          <thead>
            <tr>
              <th style={checkboxTh}>
                <input
                  type="checkbox"
                  checked={selectedUserIds.size > 0 && selectedUserIds.size === users.filter(u => !PROTECTED_USERNAMES.has(u.username)).length}
                  onChange={toggleAllUsersSelected}
                  aria-label="Select all users"
                />
              </th>
              {USER_COLUMNS.map(col => {
                const active = userSort.key === col.key
                return (
                  <th key={col.key} style={th} aria-sort={active ? (userSort.dir === 'asc' ? 'ascending' : 'descending') : 'none'}>
                    <button
                      style={sortBtn}
                      onClick={() => setUserSort(prev =>
                        prev.key === col.key
                          ? { key: col.key, dir: prev.dir === 'asc' ? 'desc' : 'asc' }
                          // Dates start newest first, text A to Z.
                          : { key: col.key, dir: col.key === 'createdAt' || col.key === 'lastSeenAt' ? 'desc' : 'asc' })}
                    >
                      {col.label}
                      <span style={{ opacity: active ? 1 : 0.3 }}>{active && userSort.dir === 'asc' ? ' ▲' : ' ▼'}</span>
                    </button>
                  </th>
                )
              })}
              <th style={th} title="Has a confirmed email address, so can reset their password">Email</th>
              {featureSwitches.length > 0 && <th style={th}>Features</th>}
            </tr>
          </thead>
          <tbody>
            {sortUsers(users, userSort.key, userSort.dir).map(user => (
              <tr key={user.id} style={tr}>
                <td style={checkboxTd}>
                  {!PROTECTED_USERNAMES.has(user.username) && (
                    <input
                      type="checkbox"
                      checked={selectedUserIds.has(user.id)}
                      onChange={() => toggleUserSelected(user.id)}
                      aria-label={`Select ${user.username}`}
                    />
                  )}
                </td>
                <td style={td}>{user.username}</td>
                <td style={td}>{user.displayName}</td>
                <td style={td} title={user.lastSeenAt ? timeAgo(user.lastSeenAt) : undefined}>
                  {user.lastSeenAt ? formatDate(user.lastSeenAt) : '—'}
                </td>
                <td style={td} title={formatDate(user.createdAt)}>{timeAgo(user.createdAt)}</td>
                <td style={td} title={user.emailConfirmed ? 'Confirmed email' : 'No confirmed email'}>
                  {user.emailConfirmed ? '✓' : '—'}
                </td>
                {featureSwitches.length > 0 && (
                  <td style={td}>
                    {/* The system accounts get no grants: their features come from the server itself. */}
                    {!PROTECTED_USERNAMES.has(user.username) && (
                      <div style={grantRow}>
                        {featureSwitches.filter(sw => !SWITCH_ONLY.has(sw.feature)).map(sw => {
                          const granted = (user.features ?? []).includes(sw.feature)
                          const label = FEATURE_LABELS[sw.feature] ?? sw.feature
                          return (
                            <button
                              key={sw.feature}
                              style={granted ? grantChipOn : grantChipOff}
                              onClick={() => void handleToggleGrant(user, sw.feature)}
                              disabled={grantBusy === user.id}
                              aria-pressed={granted}
                              title={granted ? `Take ${label} away from ${user.username}` : `Give ${user.username} ${label}`}
                            >
                              {label}
                            </button>
                          )
                        })}
                      </div>
                    )}
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {token && !loading && users.length === 0 && !error && (
        <p style={emptyText}>No users.</p>
      )}
      </>)}

      {tab === 'sessions' && (<>
      <div style={subheadingRow}>
        <h2 style={subheadingNoMargin}>Sessions</h2>
        <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
          {selectedSessionIds.size > 0 && (
            <button
              style={deleteBtn}
              onClick={() => void handleBulkDeleteSessions()}
              disabled={bulkDeletingSessions}
            >
              {bulkDeletingSessions ? '…' : `Delete selected (${selectedSessionIds.size})`}
            </button>
          )}
          <button style={secondaryBtn} onClick={() => setShowImportForm(v => !v)}>
            Import
          </button>
        </div>
      </div>
      {showImportForm && (
        <form onSubmit={e => void handleImportSubmit(e)} style={importForm}>
          <input
            style={importInput}
            value={importSessionName}
            onChange={e => setImportSessionName(e.target.value.replace(/[^a-zA-Z]/g, '').toUpperCase().slice(0, 8))}
            placeholder="Session name (4-8 letters)"
            maxLength={8}
          />
          <input
            style={importInput}
            value={importOwnerName}
            onChange={e => setImportOwnerName(e.target.value)}
            placeholder="Owner username"
            title="Existing account to own the imported session"
          />
          <input
            type="file"
            accept=".ndjson,.jsonl,application/x-ndjson"
            onChange={e => setImportFile(e.target.files?.[0] ?? null)}
          />
          <button style={primaryBtn} type="submit" disabled={importing}>
            {importing ? 'Importing…' : 'Import'}
          </button>
          <button style={secondaryBtn} type="button" onClick={() => setShowImportForm(false)}>
            Cancel
          </button>
        </form>
      )}
      {sessions.length > 0 && (
        <table style={table}>
          <thead>
            <tr>
              <th style={checkboxTh}>
                <input
                  type="checkbox"
                  checked={selectedSessionIds.size === sessions.length}
                  onChange={toggleAllSessionsSelected}
                  aria-label="Select all sessions"
                />
              </th>
              <th style={th}>Name</th>
              <th style={th}>Invite code</th>
              <th style={th}>Owner</th>
              <th style={th}>Members</th>
              <th style={th}>Recording</th>
              <th style={th}>Created</th>
            </tr>
          </thead>
          <tbody>
            {sessions.map(session => {
              const isExpanded = expandedSessionId === session.sessionId
              return (
                <Fragment key={session.sessionId}>
                  <tr
                    style={{ ...tr, cursor: 'pointer', background: isExpanded ? '#f8fafc' : undefined }}
                    onClick={() => void handleSessionRowClick(session)}
                  >
                    <td style={checkboxTd} onClick={e => e.stopPropagation()}>
                      <input
                        type="checkbox"
                        checked={selectedSessionIds.has(session.sessionId)}
                        onChange={() => toggleSessionSelected(session.sessionId)}
                        aria-label={`Select ${session.sessionName}`}
                      />
                    </td>
                    <td style={td}>{session.sessionName}</td>
                    <td style={td}>
                      {session.inviteCode}
                      <a
                        href={`/code/${session.inviteCode}`}
                        target="_blank"
                        rel="noopener noreferrer"
                        onClick={e => e.stopPropagation()}
                        title="Open map"
                        style={mapLink}
                      >
                        🗺️
                      </a>
                    </td>
                    <td style={td}>{session.ownerUsername}</td>
                    <td style={td}>{session.memberCount}</td>
                    <td style={td}>{recordedSessionIds.has(session.sessionId) ? '●' : '—'}</td>
                    <td style={td}>{timeAgo(session.createdAt)}</td>
                  </tr>
                  {isExpanded && (
                    <tr>
                      <td
                        colSpan={7}
                        style={{ padding: 0, cursor: 'pointer' }}
                        onClick={() => setExpandedSessionId(null)}
                      >
                        {(() => {
                          const stats = memberStats[session.sessionId]
                          const hasRecording = recordedSessionIds.has(session.sessionId)
                          const busy = sessionActionId === session.sessionId
                          const mergeTargets = sessions.filter(s => s.sessionId !== session.sessionId)
                          return (
                            <div style={recordsPanel} onClick={e => e.stopPropagation()}>
                              <div style={recordsHeader}>
                                <span style={recordsLabel}>
                                  {stats === 'loading' ? 'Loading…'
                                    : !Array.isArray(stats) ? `Error: ${(stats as { error: string }).error}`
                                    : `${stats.length} member${stats.length !== 1 ? 's' : ''}`}
                                </span>
                                <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'flex-end', gap: '0.5rem', alignItems: 'center' }}>
                                  <LoadRouteButton
                                    style={{ ...routeBtn, opacity: uploadingRouteId === session.sessionId ? 0.6 : 1 }}
                                    onLoadRoute={file => void handleUploadRoute(session.sessionId, file)}
                                  />
                                  <button
                                    style={exportBtn}
                                    onClick={e => void handleExportRecords(e, session.sessionId, session.inviteCode)}
                                    disabled={exportingRecordsId === session.sessionId}
                                  >
                                    {exportingRecordsId === session.sessionId ? '…' : 'Export records'}
                                  </button>
                                  {/* Same tab: the admin token lives in this tab's sessionStorage, and replay needs it. */}
                                  {hasRecording && <a href={`/code/${session.inviteCode}`} style={replayLink}>▶ Replay</a>}
                                  {hasRecording && (
                                    <button
                                      style={exportBtn}
                                      onClick={() => void handleDownloadReplay(session.sessionId, session.inviteCode)}
                                      disabled={busy}
                                      title="The replay view: latest run only, run-gap trimmed"
                                    >
                                      Download replay
                                    </button>
                                  )}
                                  <button
                                    style={routeBtn}
                                    onClick={() => void handleClearLive(session)}
                                    disabled={busy}
                                    title="Clear in-memory live positions; the recording is kept"
                                  >
                                    Clear live
                                  </button>
                                  {hasRecording && mergeTargets.length > 0 && (
                                    <select
                                      style={mergeSelect}
                                      value=""
                                      disabled={busy}
                                      onChange={e => { if (e.target.value) void handleMergeInto(session, e.target.value) }}
                                      title="Move this session's recording into another session"
                                    >
                                      <option value="">Merge into…</option>
                                      {mergeTargets.map(t => (
                                        <option key={t.sessionId} value={t.sessionId}>{t.sessionName} ({t.inviteCode})</option>
                                      ))}
                                    </select>
                                  )}
                                  <button style={collapseBtn} onClick={() => setExpandedSessionId(null)}>✕</button>
                                </div>
                              </div>
                              {Array.isArray(stats) && stats.length === 0 && (
                                <p style={{ padding: '0.5rem 0.75rem', color: '#94a3b8', fontSize: '0.85rem' }}>No members.</p>
                              )}
                              {Array.isArray(stats) && stats.length > 0 && (
                                <table style={{ ...table, fontSize: '0.8rem' }}>
                                  <thead>
                                    <tr>
                                      <th style={recTh}>Name</th>
                                      <th style={recTh}>Role</th>
                                      <th style={recTh}>Positions</th>
                                      <th style={recTh}>Last position</th>
                                    </tr>
                                  </thead>
                                  <tbody>
                                    {stats.map((m, i) => (
                                      <tr key={i} style={{ borderBottom: '1px solid #f1f5f9' }}>
                                        <td style={{ ...recTd, fontWeight: 600 }}>{m.displayName}</td>
                                        <td style={{ ...recTd, color: '#64748b' }}>{m.role}</td>
                                        <td style={recTd}>{m.positionCount}</td>
                                        <td style={{ ...recTd, color: '#64748b' }}>{m.lastPositionAt ? timeAgo(m.lastPositionAt) : '—'}</td>
                                      </tr>
                                    ))}
                                  </tbody>
                                </table>
                              )}
                            </div>
                          )
                        })()}
                      </td>
                    </tr>
                  )}
                </Fragment>
              )
            })}
          </tbody>
        </table>
      )}
      {token && !loading && sessions.length === 0 && !error && (
        <p style={emptyText}>No sessions.</p>
      )}
      </>)}

      {tab === 'sessions' && token && (
        <>
          <div style={subheadingRow}>
            <h2 style={subheadingNoMargin}>Server log</h2>
            <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
              <button style={secondaryBtn} onClick={() => void handleLoadLog()} disabled={logBusy}>
                {logLines === null ? 'Load' : 'Refresh'}
              </button>
              {logLines !== null && (
                <button style={deleteBtn} onClick={() => void handleClearLog()} disabled={logBusy}>
                  Clear
                </button>
              )}
            </div>
          </div>
          {logLines !== null && (
            logLines.length === 0
              ? <p style={emptyText}>Log is empty.</p>
              : <pre style={logPre}>{logLines.join('\n')}</pre>
          )}
        </>
      )}

      {tab === 'go' && token && (
        <>
          <h2 style={subheadingNoMargin}>Go runs</h2>
          <p style={featuresNote}>
            Newest first. Replay shows the runner only (no crew or nearby dots). Runs and their positions are
            deleted after the casual retention period (7 days by default).
          </p>
          {goRuns === 'unsupported' && <p style={errorText}>This server doesn't support Go run replay yet.</p>}
          {goRuns === null && <p style={emptyText}>Loading…</p>}
          {Array.isArray(goRuns) && goRuns.length === 0 && <p style={emptyText}>No Go runs stored.</p>}
          {Array.isArray(goRuns) && goRuns.length > 0 && (
            <table style={table}>
              <thead>
                <tr>
                  <th style={th}>Runner</th>
                  <th style={th}>Started</th>
                  <th style={th}>Length</th>
                  <th style={th}>Positions</th>
                  <th style={th}>Status</th>
                  <th style={th}></th>
                </tr>
              </thead>
              <tbody>
                {goRuns.map(run => (
                  <tr key={run.runId} style={tr}>
                    <td style={td} title={run.username}>{run.displayName}</td>
                    <td style={td} title={new Date(run.startedAt).toLocaleString()}>{timeAgo(run.startedAt)}</td>
                    <td style={td}>{runLength(run)}</td>
                    <td style={td}>{run.positionCount}</td>
                    <td style={td}>{run.endedAt === null ? 'Out now' : run.stoppedByUser ? 'Stopped' : 'Timed out'}</td>
                    <td style={td}>
                      {/* Same tab: the admin token lives in this tab's sessionStorage. */}
                      {run.positionCount > 0
                        ? (
                          <span style={{ display: 'inline-flex', alignItems: 'center', gap: '0.5rem' }}>
                            <a href={`/admin/go/${run.runId}`} style={replayLink}>▶ Replay</a>
                            <button style={exportBtn} onClick={() => void handleDownloadGoRun(run.runId, run.displayName)}>
                              Download
                            </button>
                          </span>
                        )
                        : '—'}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </>
      )}

      {tab === 'groups' && token && <GroupsTab serverUrl={serverUrl} token={token} />}

      {tab === 'bots' && token && <BotsTab serverUrl={serverUrl} token={token} />}

      {tab === 'crew' && token && <CrewTab serverUrl={serverUrl} token={token} />}

      {tab === 'activity' && token && <ActivityTab serverUrl={serverUrl} token={token} />}

      {tab === 'email' && token && <EmailTab serverUrl={serverUrl} token={token} />}

      {tab === 'palette' && (
        <>
          {/* Same-origin static page (client/public), so the frame can follow its content's height.
              The version in the query makes each release load a fresh copy instead of a cached one. */}
          <iframe
            ref={playgroundRef}
            src={`/palette-playground.html?v=${encodeURIComponent(APP_VERSION)}`}
            title="Palette playground"
            style={playgroundFrame}
            scrolling="no"
            onLoad={() => {
              const f = playgroundRef.current
              const doc = f?.contentDocument
              if (!f || !doc) return
              const fit = () => { f.style.height = `${doc.documentElement.scrollHeight}px` }
              fit()
              sendPlaygroundContext()
              // Content height changes after load (fonts, snapshots, the layout going single-column).
              new ResizeObserver(fit).observe(doc.body)
            }}
          />
        </>
      )}
    </div>
  )
}

// First to last stored position, e.g. "1 h 12 min".
function runLength(run: AdminCasualRun): string {
  if (!run.firstPositionAt || !run.lastPositionAt) return '—'
  const mins = Math.round((Date.parse(run.lastPositionAt) - Date.parse(run.firstPositionAt)) / 60_000)
  if (mins < 60) return `${mins} min`
  return `${Math.floor(mins / 60)} h ${mins % 60} min`
}

const replayLink: React.CSSProperties = {
  color: '#3b82f6',
  textDecoration: 'none',
  fontWeight: 600,
  whiteSpace: 'nowrap',
}

const page: React.CSSProperties = {
  // Wide enough for the Activity tab's lines and the tables; the palette playground goes wider still.
  maxWidth: 1024,
  margin: '2rem auto',
  padding: '0 1rem',
  fontFamily: 'system-ui, sans-serif',
}

const tabBar: React.CSSProperties = {
  display: 'flex',
  gap: '0.25rem',
  borderBottom: '1px solid #e2e8f0',
  marginBottom: '1rem',
}

const tabBtn: React.CSSProperties = {
  padding: '0.5rem 1rem',
  border: 'none',
  borderBottom: '2px solid transparent',
  background: 'none',
  color: '#64748b',
  cursor: 'pointer',
  fontFamily: 'system-ui, sans-serif',
  fontSize: '0.95rem',
  fontWeight: 600,
}

const tabBtnActive: React.CSSProperties = {
  ...tabBtn,
  color: '#1e293b',
  borderBottomColor: '#3b82f6',
}

const playgroundFrame: React.CSSProperties = {
  width: '100%',
  height: 1400,
  border: '1px solid #e2e8f0',
  borderRadius: 8,
}

const subheading: React.CSSProperties = {
  fontSize: '1.1rem',
  fontWeight: 700,
  margin: '2rem 0 0.75rem',
}

const subheadingNoMargin: React.CSSProperties = {
  ...subheading,
  margin: 0,
}

const subheadingRow: React.CSSProperties = {
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'space-between',
  gap: '0.75rem',
  margin: '2rem 0 0.75rem',
}

const heading: React.CSSProperties = {
  fontSize: '1.4rem',
  fontWeight: 700,
  marginBottom: '1rem',
}

const tokenForm: React.CSSProperties = {
  display: 'flex',
  gap: '0.5rem',
  marginBottom: '1rem',
}

const tokenInput_: React.CSSProperties = {
  flex: 1,
  fontSize: '1rem',
  padding: '0.5rem 0.75rem',
  borderRadius: 6,
  border: '1.5px solid #ccc',
}

const importForm: React.CSSProperties = {
  display: 'flex',
  flexWrap: 'wrap',
  gap: '0.5rem',
  alignItems: 'center',
  marginBottom: '0.75rem',
  padding: '0.75rem',
  background: '#f8fafc',
  border: '1px solid #e2e8f0',
  borderRadius: 6,
}

const importInput: React.CSSProperties = {
  fontSize: '0.9rem',
  padding: '0.4rem 0.6rem',
  borderRadius: 6,
  border: '1.5px solid #ccc',
}

const toolbar: React.CSSProperties = {
  display: 'flex',
  gap: '0.5rem',
  marginBottom: '1rem',
}

const primaryBtn: React.CSSProperties = {
  padding: '0.5rem 1rem',
  borderRadius: 6,
  border: 'none',
  background: '#3b82f6',
  color: '#fff',
  cursor: 'pointer',
  fontFamily: 'system-ui, sans-serif',
  fontSize: '0.9rem',
  fontWeight: 600,
}

const grantRow: React.CSSProperties = {
  display: 'flex',
  flexWrap: 'wrap',
  gap: '0.3rem',
}

const grantChipOff: React.CSSProperties = {
  padding: '0.15rem 0.5rem',
  borderRadius: 999,
  border: '1px solid #cbd5e1',
  background: '#fff',
  color: '#64748b',
  fontSize: '0.75rem',
  cursor: 'pointer',
}

const grantChipOn: React.CSSProperties = {
  ...grantChipOff,
  border: '1px solid #1e293b',
  background: '#1e293b',
  color: '#fff',
  fontWeight: 600,
}

const secondaryBtn: React.CSSProperties = {
  ...primaryBtn,
  background: '#f1f5f9',
  color: '#1e293b',
  border: '1px solid #e2e8f0',
}

const deleteBtn: React.CSSProperties = {
  ...primaryBtn,
  background: '#ef4444',
  fontSize: '0.8rem',
  padding: '0.3rem 0.6rem',
}

const exportBtn: React.CSSProperties = {
  ...primaryBtn,
  background: '#0ea5e9',
  fontSize: '0.75rem',
  padding: '0.2rem 0.5rem',
}

const routeBtn: React.CSSProperties = {
  ...primaryBtn,
  background: '#64748b',
  fontSize: '0.75rem',
  padding: '0.2rem 0.5rem',
}

const mergeSelect: React.CSSProperties = {
  fontSize: '0.75rem',
  padding: '0.15rem 0.3rem',
  borderRadius: 6,
  border: '1px solid #cbd5e1',
  background: '#fff',
}

const logPre: React.CSSProperties = {
  maxHeight: 400,
  overflow: 'auto',
  background: '#0f172a',
  color: '#e2e8f0',
  fontSize: '0.75rem',
  padding: '0.75rem',
  borderRadius: 6,
  whiteSpace: 'pre-wrap',
  wordBreak: 'break-word',
}

const collapseBtn: React.CSSProperties = {
  background: 'none',
  border: 'none',
  cursor: 'pointer',
  color: '#94a3b8',
  fontSize: '0.85rem',
  padding: '0.1rem 0.3rem',
  lineHeight: 1,
}

const featuresNote: React.CSSProperties = {
  margin: '0.25rem 0 0.75rem',
  fontSize: '0.875rem',
  opacity: 0.7,
}

const errorText: React.CSSProperties = {
  color: '#dc2626',
  marginBottom: '1rem',
  whiteSpace: 'pre-line',
}

const emptyText: React.CSSProperties = {
  color: '#64748b',
}

const table: React.CSSProperties = {
  width: '100%',
  borderCollapse: 'collapse',
  fontSize: '0.9rem',
}

const th: React.CSSProperties = {
  textAlign: 'left',
  padding: '0.5rem 0.75rem',
  borderBottom: '2px solid #e2e8f0',
  color: '#64748b',
  fontWeight: 600,
}

const sortBtn: React.CSSProperties = {
  background: 'none',
  border: 'none',
  padding: 0,
  font: 'inherit',
  color: 'inherit',
  cursor: 'pointer',
  whiteSpace: 'nowrap',
}

const tr: React.CSSProperties = {
  borderBottom: '1px solid #f1f5f9',
}

const td: React.CSSProperties = {
  padding: '0.5rem 0.75rem',
  verticalAlign: 'middle',
}

const checkboxTh: React.CSSProperties = {
  ...th,
  width: '1%',
  whiteSpace: 'nowrap',
}

const checkboxTd: React.CSSProperties = {
  ...td,
  width: '1%',
  whiteSpace: 'nowrap',
}

const mapLink: React.CSSProperties = {
  marginLeft: '0.5rem',
  textDecoration: 'none',
}

const versionText: React.CSSProperties = {
  color: '#94a3b8',
  fontSize: '0.75rem',
  marginBottom: '1rem',
}

const simulatorLink: React.CSSProperties = {
  display: 'inline-block',
  marginBottom: '1rem',
  color: '#3b82f6',
  fontSize: '0.85rem',
  fontWeight: 600,
  textDecoration: 'none',
}

const recordsPanel: React.CSSProperties = {
  background: '#f8fafc',
  borderTop: '1px solid #e2e8f0',
  borderBottom: '2px solid #e2e8f0',
}

const recordsHeader: React.CSSProperties = {
  display: 'flex',
  justifyContent: 'space-between',
  alignItems: 'center',
  padding: '0.4rem 0.75rem',
  borderBottom: '1px solid #e2e8f0',
}

const recordsLabel: React.CSSProperties = {
  fontSize: '0.8rem',
  color: '#64748b',
  fontWeight: 600,
}

const recTh: React.CSSProperties = {
  textAlign: 'left',
  padding: '0.3rem 0.75rem',
  borderBottom: '1px solid #e2e8f0',
  color: '#94a3b8',
  fontWeight: 600,
  background: '#f8fafc',
}

const recTd: React.CSSProperties = {
  padding: '0.25rem 0.75rem',
  verticalAlign: 'middle',
  fontFamily: 'monospace',
  fontSize: '0.8rem',
}

