import { useState } from 'react'
import { apiHeaders } from './apiHeaders'

// The admin Server log tab: the server's in-memory log buffer (GET and DELETE /log).
export default function ServerLogTab({ serverUrl, token }: { serverUrl: string; token: string }) {
  const [logLines, setLogLines] = useState<string[] | null>(null)
  const [logBusy, setLogBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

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

  return (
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
      {error && <p style={errorText}>{error}</p>}
    </>
  )
}

const subheadingRow: React.CSSProperties = {
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'space-between',
  gap: '0.75rem',
  margin: '2rem 0 0.75rem',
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
const emptyText: React.CSSProperties = {
  color: '#64748b',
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
const errorText: React.CSSProperties = {
  color: '#dc2626',
  marginBottom: '1rem',
  whiteSpace: 'pre-line',
}
