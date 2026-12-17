import { useCallback, useEffect, useState } from 'react'
import { apiHeaders } from './apiHeaders'

// The admin Crew tab: see anyone's crew, and make or remove crew links by hand (for when an account was deleted
// and its crew went with it). Every change asks "Are you sure?" first. Server: Controllers/AdminCrewController.cs.

interface AdminUser { id: string; username: string; displayName: string }
interface CrewMember { userId: string; nickname: string | null; displayName: string; since: string }

export default function CrewTab({ serverUrl, token }: { serverUrl: string; token: string }) {
  const [users, setUsers] = useState<AdminUser[] | 'loading' | { error: string }>('loading')
  const [personId, setPersonId] = useState('')
  const [otherId, setOtherId] = useState('')
  const [crew, setCrew] = useState<CrewMember[] | null>(null)
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)
  const [busy, setBusy] = useState(false)

  const headers = { ...apiHeaders(token, 'web-admin'), 'Content-Type': 'application/json' }

  useEffect(() => {
    void (async () => {
      try {
        const res = await fetch(`${serverUrl}/admin/users`, { headers: apiHeaders(token, 'web-admin') })
        if (!res.ok) { setUsers({ error: `HTTP ${res.status}` }); return }
        const all = await res.json() as AdminUser[]
        setUsers([...all].sort((a, b) => a.username.localeCompare(b.username)))
      } catch (e) {
        setUsers({ error: e instanceof Error ? e.message : String(e) })
      }
    })()
  }, [serverUrl, token])

  const loadCrew = useCallback(async (userId: string) => {
    if (!userId) { setCrew(null); return }
    try {
      const res = await fetch(`${serverUrl}/admin/users/${encodeURIComponent(userId)}/crew`, {
        headers: apiHeaders(token, 'web-admin'),
      })
      if (!res.ok) { setCrew(null); setMessage({ ok: false, text: `Couldn't load crew: HTTP ${res.status}` }); return }
      setCrew(((await res.json()) as { crew: CrewMember[] }).crew)
    } catch (e) {
      setCrew(null)
      setMessage({ ok: false, text: e instanceof Error ? e.message : String(e) })
    }
  }, [serverUrl, token])

  useEffect(() => { void loadCrew(personId) }, [personId, loadCrew])

  const list = Array.isArray(users) ? users : []
  const nameOf = (id: string) => {
    const u = list.find(x => x.id === id)
    return u ? `${u.displayName} (${u.username})` : id
  }

  async function send(method: 'POST' | 'DELETE', path: string, body: unknown, success: string) {
    setBusy(true)
    setMessage(null)
    try {
      const res = await fetch(`${serverUrl}${path}`, {
        method, headers, body: body === undefined ? undefined : JSON.stringify(body),
      })
      if (!res.ok) {
        const error = await res.json().then(j => (j as { error?: string }).error).catch(() => undefined)
        setMessage({ ok: false, text: error ?? `HTTP ${res.status}` })
        return
      }
      setMessage({ ok: true, text: success })
      await loadCrew(personId)
    } catch (e) {
      setMessage({ ok: false, text: e instanceof Error ? e.message : String(e) })
    } finally {
      setBusy(false)
    }
  }

  function addLink() {
    const a = list.find(u => u.id === personId)
    const b = list.find(u => u.id === otherId)
    if (!a || !b) return
    if (!window.confirm(`Are you sure? Make ${nameOf(a.id)} and ${nameOf(b.id)} crew? They'll see each other straight away.`)) return
    void send('POST', '/admin/crew', { usernameA: a.username, usernameB: b.username },
      `${a.displayName} and ${b.displayName} are now crew.`)
  }

  function removeLink(member: CrewMember) {
    if (!window.confirm(`Are you sure? Remove ${nameOf(personId)} and ${nameOf(member.userId)} from each other's crew?`)) return
    void send('DELETE', `/admin/crew/${encodeURIComponent(personId)}/${encodeURIComponent(member.userId)}`, undefined,
      'Removed.')
  }

  return (
    <>
      <h2 style={subheading}>Crew</h2>
      <p style={note}>
        Pick a person to see their crew. To rebuild a link, pick the second person and add them. Crew links are mutual,
        so both people see each other. Blocked pairs and full crews are still refused.
      </p>
      {users === 'loading' && <p style={muted}>Loading…</p>}
      {typeof users === 'object' && !Array.isArray(users) && <p style={errorText}>Couldn't load users: {users.error}</p>}
      {Array.isArray(users) && (
        <div style={panel}>
          <div style={formGrid}>
            <label style={field}>
              <span style={fieldLabel}>Person</span>
              <select style={input} value={personId} onChange={e => { setPersonId(e.target.value); setMessage(null) }}>
                <option value="">Choose…</option>
                {users.map(u => <option key={u.id} value={u.id}>{u.displayName} ({u.username})</option>)}
              </select>
            </label>
            <label style={field}>
              <span style={fieldLabel}>Add to their crew</span>
              <select style={input} value={otherId} onChange={e => setOtherId(e.target.value)}>
                <option value="">Choose…</option>
                {users.filter(u => u.id !== personId).map(u => (
                  <option key={u.id} value={u.id}>{u.displayName} ({u.username})</option>
                ))}
              </select>
            </label>
          </div>
          <div style={{ marginTop: '0.75rem' }}>
            <button style={primaryBtn} disabled={busy || !personId || !otherId} onClick={addLink}>Add as crew…</button>
          </div>
        </div>
      )}
      {message && <p style={message.ok ? okText : errorText}>{message.text}</p>}
      {personId && crew && (
        crew.length === 0 ? <p style={muted}>{nameOf(personId)} has no crew.</p> : (
          <table style={table}>
            <thead>
              <tr><th style={th}>Crew of {nameOf(personId)}</th><th style={th}>Since</th><th style={th} /></tr>
            </thead>
            <tbody>
              {crew.map(m => (
                <tr key={m.userId} style={tr}>
                  <td style={td}>{nameOf(m.userId)}{m.nickname && <span style={hint}> · nickname {m.nickname}</span>}</td>
                  <td style={td}>{new Date(m.since).toLocaleString()}</td>
                  <td style={td}>
                    <button style={smallBtn} disabled={busy} onClick={() => removeLink(m)}>Remove…</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )
      )}
    </>
  )
}

const subheading: React.CSSProperties = { fontSize: '1.1rem', fontWeight: 700, margin: 0 }
const note: React.CSSProperties = { margin: '0.25rem 0 0.75rem', fontSize: '0.875rem', opacity: 0.7 }
const muted: React.CSSProperties = { color: '#64748b' }
const errorText: React.CSSProperties = { color: '#dc2626', margin: '0.5rem 0' }
const okText: React.CSSProperties = { color: '#15803d', margin: '0.5rem 0' }
const table: React.CSSProperties = { width: '100%', borderCollapse: 'collapse', fontSize: '0.9rem' }
const th: React.CSSProperties = {
  textAlign: 'left', padding: '0.5rem 0.75rem', borderBottom: '2px solid #e2e8f0', color: '#64748b', fontWeight: 600,
}
const tr: React.CSSProperties = { borderBottom: '1px solid #f1f5f9' }
const td: React.CSSProperties = { padding: '0.5rem 0.75rem', verticalAlign: 'middle' }
const panel: React.CSSProperties = {
  padding: '1rem', background: '#f8fafc', borderTop: '1px solid #e2e8f0', borderBottom: '2px solid #e2e8f0', marginBottom: '0.5rem',
}
const formGrid: React.CSSProperties = {
  display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(16rem, 1fr))', gap: '0.75rem 1rem',
}
const field: React.CSSProperties = { display: 'flex', flexDirection: 'column', gap: '0.25rem' }
const fieldLabel: React.CSSProperties = { fontSize: '0.8rem', fontWeight: 600, color: '#475569' }
const hint: React.CSSProperties = { fontSize: '0.75rem', color: '#64748b' }
const input: React.CSSProperties = {
  fontSize: '0.9rem', padding: '0.4rem 0.6rem', borderRadius: 6, border: '1.5px solid #ccc', background: '#fff',
}
const primaryBtn: React.CSSProperties = {
  padding: '0.5rem 1rem', borderRadius: 6, border: 'none', background: '#3b82f6', color: '#fff', cursor: 'pointer',
  fontFamily: 'system-ui, sans-serif', fontSize: '0.9rem', fontWeight: 600,
}
const smallBtn: React.CSSProperties = {
  ...primaryBtn, background: '#f1f5f9', color: '#1e293b', border: '1px solid #e2e8f0', fontSize: '0.75rem', padding: '0.2rem 0.5rem',
}
