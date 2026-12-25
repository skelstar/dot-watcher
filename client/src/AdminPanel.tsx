import { useEffect, useLayoutEffect, useRef, useState, type FormEvent } from 'react'
import { apiHeaders } from './apiHeaders'
import ServerLogTab from './ServerLogTab.tsx'
import { timeAgo } from './timeAgo.ts'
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

// Owns imported demo sessions (see ImportSessionForm's default owner); excluded from bulk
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

type AdminTab = 'users' | 'groups' | 'log' | 'bots' | 'crew' | 'go' | 'activity' | 'email' | 'palette'
const TABS: { id: AdminTab; label: string }[] = [
  { id: 'users', label: 'Users 👨🏻‍🦲' },
  { id: 'groups', label: 'Groups' },
  { id: 'bots', label: 'Bots 🤖' },
  { id: 'crew', label: 'Crew ' },
  { id: 'go', label: 'Go runs' },
  { id: 'activity', label: 'Activity' },
  { id: 'email', label: 'Email' },
  { id: 'log', label: 'Server log' },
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
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)
  const [selectedUserIds, setSelectedUserIds] = useState<Set<string>>(new Set())
  const [bulkDeletingUsers, setBulkDeletingUsers] = useState(false)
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
      const [usersRes, switchesRes] = await Promise.all([
        fetch(`${serverUrl}/admin/users`, { headers }),
        fetch(`${serverUrl}/admin/features`, { headers }),
      ])
      if (usersRes.status === 401) {
        setError('Invalid bearer token.')
        return
      }
      if (!usersRes.ok) {
        setError('Failed to load data.')
        return
      }
      setUsers(await usersRes.json() as AdminUser[])
      // Absent on an older server, which is said in the Features section rather than hiding it.
      setSwitchesUnavailable(!switchesRes.ok)
      setFeatureSwitches(switchesRes.ok ? await switchesRes.json() as FeatureSwitch[] : [])
      void loadGoRuns(bearerToken)
      setSelectedUserIds(new Set())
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

      {tab === 'log' && token && <ServerLogTab serverUrl={serverUrl} token={token} />}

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
