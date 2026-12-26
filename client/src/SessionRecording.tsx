import { useCallback, useEffect, useState } from 'react'
import { apiHeaders } from './apiHeaders'
import LoadRouteButton from './LoadRouteButton.tsx'
import { timeAgo } from './timeAgo.ts'

// The data side of one session in the admin Groups tab: its recording (export, replay, download, merge),
// route upload, live positions, and how many positions each member has sent.

export interface SessionRef {
  sessionId: string
  sessionName: string
  inviteCode: string
}

interface MemberStats {
  displayName: string
  role: string
  positionCount: number
  lastPositionAt: string | null
}

export default function SessionRecording({ serverUrl, token, session, hasRecording, others, onChanged }: {
  serverUrl: string
  token: string
  session: SessionRef
  hasRecording: boolean
  // Every session, for "Merge into…".
  others: SessionRef[]
  onChanged: () => void
}) {
  const [stats, setStats] = useState<MemberStats[] | 'loading' | { error: string }>('loading')
  const [uploadingRouteId, setUploadingRouteId] = useState<string | null>(null)
  const [exportingRecordsId, setExportingRecordsId] = useState<string | null>(null)
  const [sessionActionId, setSessionActionId] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const loadStats = useCallback(async () => {
    try {
      const r = await fetch(`${serverUrl}/admin/sessions/${session.sessionId}/member-stats`, {
        headers: apiHeaders(token, 'web-admin'),
      })
      setStats(r.ok ? await r.json() as MemberStats[] : { error: `HTTP ${r.status}` })
    } catch (e) {
      setStats({ error: String(e) })
    }
  }, [serverUrl, token, session.sessionId])

  useEffect(() => { void loadStats() }, [loadStats])

  // Fetched with the bearer token (unlike the plain map link) because /records/export requires
  // auth, so the download has to go through fetch + a Blob rather than a plain <a href>.
  async function handleExportRecords(sessionId: string, inviteCode: string) {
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
  async function handleClearLive(session: SessionRef) {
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
  async function handleMergeInto(source: SessionRef, targetId: string) {
    const target = mergeTargets.find(s => s.sessionId === targetId)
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
      onChanged()
      await loadStats()
    } catch {
      setError('Network error.')
    } finally {
      setSessionActionId(null)
    }
  }

  const busy = sessionActionId === session.sessionId
  const mergeTargets = others.filter(s => s.sessionId !== session.sessionId)

  return (
    <div style={recordsPanel}>
      <div style={recordsHeader}>
        <span style={recordsLabel}>
          {stats === 'loading' ? 'Loading…'
            : !Array.isArray(stats) ? `Error: ${stats.error}`
            : `Recording · ${stats.length} member${stats.length !== 1 ? 's' : ''}`}
        </span>
        <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'flex-end', gap: '0.5rem', alignItems: 'center' }}>
          <a href={`/code/${session.inviteCode}`} target="_blank" rel="noopener noreferrer" style={replayLink}>
            🗺️ Open map
          </a>
          <LoadRouteButton
            style={{ ...routeBtn, opacity: uploadingRouteId === session.sessionId ? 0.6 : 1 }}
            onLoadRoute={file => void handleUploadRoute(session.sessionId, file)}
          />
          <button
            style={exportBtn}
            onClick={() => void handleExportRecords(session.sessionId, session.inviteCode)}
            disabled={exportingRecordsId === session.sessionId}
          >
            {exportingRecordsId === session.sessionId ? '…' : 'Export records'}
          </button>
          {/* Same tab: the admin token lives in this tab's sessionStorage, and replay needs it. */}
          {hasRecording && <a href={`/code/${session.inviteCode}`} style={replayLink}>▶ Map replay</a>}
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
        </div>
      </div>
      {error && <p style={errorText}>{error}</p>}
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
const routeBtn: React.CSSProperties = {
  ...primaryBtn,
  background: '#64748b',
  fontSize: '0.75rem',
  padding: '0.2rem 0.5rem',
}
const exportBtn: React.CSSProperties = {
  ...primaryBtn,
  background: '#0ea5e9',
  fontSize: '0.75rem',
  padding: '0.2rem 0.5rem',
}
const replayLink: React.CSSProperties = {
  color: '#3b82f6',
  textDecoration: 'none',
  fontWeight: 600,
  whiteSpace: 'nowrap',
}
const mergeSelect: React.CSSProperties = {
  fontSize: '0.75rem',
  padding: '0.15rem 0.3rem',
  borderRadius: 6,
  border: '1px solid #cbd5e1',
  background: '#fff',
}
const table: React.CSSProperties = {
  width: '100%',
  borderCollapse: 'collapse',
  fontSize: '0.9rem',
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
const errorText: React.CSSProperties = {
  color: '#dc2626',
  marginBottom: '1rem',
  whiteSpace: 'pre-line',
}
