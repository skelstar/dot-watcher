import { useCallback, useEffect, useState, type CSSProperties } from 'react'
import { apiHeaders } from './apiHeaders'
import { parseGpxCoordinates } from './gpx.ts'
import { buildInstruction, formatPace, parsePace, routeLengthMeters, type BotFormValues } from './botForm.ts'

// The admin Bots tab (see .ai/plans/bot-dot-army.md): send a robot runner into a group. The server only relays to the
// bot service (Controllers/AdminBotsController.cs), which joins the group as a guest and walks the GPX route. A group
// must allow guests (the Groups tab) and the "Join without an account" switch must be on.

interface AdminGroup {
  sessionId: string
  sessionName: string
  inviteCode: string
  status: 'active' | 'expired' | 'ended'
  allowGuests?: boolean
  shownBy?: string
}

interface BotInfo {
  botId: string
  status: string
  detail: string
  startAt: string
  endsAt: string
}

type BotList = { configured: boolean; bots: BotInfo[] } | 'loading' | { error: string }

const EMPTY: BotFormValues = {
  inviteCode: '', initials: '', raceNumber: '', name: '', pace: '6:00', spreadPct: '5',
  startInMinutes: '', endStillSeconds: '120', gpx: '',
}

const OVER = new Set(['Finished', 'Stopped', 'Failed'])

export default function BotsTab({ serverUrl, token }: { serverUrl: string; token: string }) {
  const headers = useCallback(() => apiHeaders(token, 'web-admin'), [token])
  const [groups, setGroups] = useState<AdminGroup[]>([])
  const [bots, setBots] = useState<BotList>('loading')
  const [form, setForm] = useState<BotFormValues>(EMPTY)
  const [fileName, setFileName] = useState('')
  const [routeKm, setRouteKm] = useState<number | null>(null)
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)
  const [sending, setSending] = useState(false)

  const loadBots = useCallback(async () => {
    try {
      const res = await fetch(`${serverUrl}/admin/bots`, { headers: headers() })
      if (!res.ok) { setBots({ error: `HTTP ${res.status}` }); return }
      setBots(await res.json() as { configured: boolean; bots: BotInfo[] })
    } catch (e) {
      setBots({ error: e instanceof Error ? e.message : String(e) })
    }
  }, [serverUrl, headers])

  useEffect(() => {
    void loadBots()
    const timer = window.setInterval(() => void loadBots(), 10_000)
    return () => window.clearInterval(timer)
  }, [loadBots])

  useEffect(() => {
    void (async () => {
      try {
        const res = await fetch(`${serverUrl}/admin/groups`, { headers: headers() })
        if (res.ok) setGroups((await res.json() as AdminGroup[]).filter(g => g.status === 'active' && g.allowGuests))
      } catch { /* the form just has no groups to pick */ }
    })()
  }, [serverUrl, headers])

  const group = groups.find(g => g.inviteCode === form.inviteCode)
  const byNumber = group?.shownBy === 'number'
  const set = (patch: Partial<BotFormValues>) => setForm(f => ({ ...f, ...patch }))

  async function chooseFile(file: File | undefined) {
    setMessage(null)
    if (!file) return
    try {
      const text = await file.text()
      const points = parseGpxCoordinates(text)
      if (points.length < 2) throw new Error('That GPX has no track points.')
      set({ gpx: text })
      setFileName(file.name)
      setRouteKm(routeLengthMeters(points) / 1000)
    } catch (e) {
      set({ gpx: '' })
      setFileName('')
      setRouteKm(null)
      setMessage({ ok: false, text: e instanceof Error ? e.message : String(e) })
    }
  }

  async function send() {
    const built = buildInstruction(form, `admin-${crypto.randomUUID().slice(0, 8)}`, new Date())
    if (!built.ok) { setMessage({ ok: false, text: built.error }); return }
    setSending(true)
    setMessage(null)
    try {
      const res = await fetch(`${serverUrl}/admin/bots`, {
        method: 'POST',
        headers: { ...headers(), 'Content-Type': 'application/json' },
        body: JSON.stringify(built.body),
      })
      if (res.ok) {
        setMessage({ ok: true, text: 'Sent. The bot joins a minute before its start time.' })
        void loadBots()
      } else {
        const reason = await res.json().then((j: { error?: string }) => j.error).catch(() => undefined)
        setMessage({ ok: false, text: reason ?? `The server said HTTP ${res.status}.` })
      }
    } catch (e) {
      setMessage({ ok: false, text: e instanceof Error ? e.message : String(e) })
    } finally {
      setSending(false)
    }
  }

  async function stop(botId: string) {
    await fetch(`${serverUrl}/admin/bots/${encodeURIComponent(botId)}`, { method: 'DELETE', headers: headers() })
    void loadBots()
  }

  const pace = parsePace(form.pace)
  const estimate = routeKm !== null && pace !== null ? Math.round((routeKm * pace) / 60) : null
  const configured = typeof bots === 'object' && 'configured' in bots ? bots.configured : true

  return (
    <>
      <h2 style={subheading}>Bots</h2>
      <p style={note}>
        Send a robot runner into a group. It joins as a guest, walks the route at its pace, stands still at the end,
        then goes. The group needs “Allow guests” (Groups tab) and the “Join without an account” switch must be on.
        The server deletes a bot soon after it stops.
      </p>

      {!configured && (
        <p style={errorText}>The bot service isn't set up on this server (Bots:ServiceUrl and Bots:ServiceToken), so nothing can be sent.</p>
      )}

      <div style={panel}>
        <div style={formGrid}>
          <label style={field}>
            <span style={fieldLabel}>Group (allows guests)</span>
            <select style={inputStyle} value={form.inviteCode} onChange={e => set({ inviteCode: e.target.value })}>
              <option value="">{groups.length ? 'Choose a group…' : 'No active group allows guests'}</option>
              {groups.map(g => (
                <option key={g.sessionId} value={g.inviteCode}>{g.sessionName} ({g.inviteCode})</option>
              ))}
            </select>
          </label>
          {byNumber ? (
            <label style={field}>
              <span style={fieldLabel}>Race number</span>
              <input style={inputStyle} value={form.raceNumber} onChange={e => set({ raceNumber: e.target.value })} placeholder="142" />
            </label>
          ) : (
            <label style={field}>
              <span style={fieldLabel}>Initials (1 or 2 letters)</span>
              <input style={inputStyle} value={form.initials} maxLength={2} onChange={e => set({ initials: e.target.value })} placeholder="RJ" />
            </label>
          )}
          <label style={field}>
            <span style={fieldLabel}>Name (optional, for the organiser's list)</span>
            <input style={inputStyle} value={form.name} maxLength={40} onChange={e => set({ name: e.target.value })} />
          </label>
          <label style={field}>
            <span style={fieldLabel}>Pace per km (6:00 is 6 minutes)</span>
            <input style={inputStyle} value={form.pace} onChange={e => set({ pace: e.target.value })} />
          </label>
          <label style={field}>
            <span style={fieldLabel}>Pace spread % (so a crowd isn't in step)</span>
            <input style={inputStyle} value={form.spreadPct} onChange={e => set({ spreadPct: e.target.value })} />
          </label>
          <label style={field}>
            <span style={fieldLabel}>Starts in (minutes; empty is now)</span>
            <input style={inputStyle} value={form.startInMinutes} onChange={e => set({ startInMinutes: e.target.value })} />
          </label>
          <label style={field}>
            <span style={fieldLabel}>Stands still at the end (seconds)</span>
            <input style={inputStyle} value={form.endStillSeconds} onChange={e => set({ endStillSeconds: e.target.value })} />
          </label>
          <label style={field}>
            <span style={fieldLabel}>Route (GPX file)</span>
            <input type="file" accept=".gpx,application/gpx+xml,text/xml" onChange={e => void chooseFile(e.target.files?.[0])} />
            {routeKm !== null && (
              <span style={muted}>
                {fileName}: {routeKm.toFixed(1)} km{estimate !== null ? `, about ${estimate} min at ${formatPace(pace!)}` : ''}
              </span>
            )}
          </label>
        </div>
        <div style={{ marginTop: '1rem', display: 'flex', gap: '0.75rem', alignItems: 'center' }}>
          <button style={primaryBtn} disabled={sending || !configured} onClick={() => void send()}>
            {sending ? 'Sending…' : 'Send bot'}
          </button>
          {message && <span style={message.ok ? okText : errorText}>{message.text}</span>}
        </div>
      </div>

      <div style={headerRow}>
        <h3 style={{ ...subheading, fontSize: '1rem' }}>Bots</h3>
        <button style={secondaryBtn} onClick={() => void loadBots()}>Refresh</button>
      </div>
      {bots === 'loading' && <p style={muted}>Loading…</p>}
      {typeof bots === 'object' && 'error' in bots && <p style={errorText}>{bots.error}</p>}
      {typeof bots === 'object' && 'bots' in bots && (bots.bots.length === 0
        ? <p style={muted}>No bots.</p>
        : (
          <table style={table}>
            <thead><tr><th style={th}>Bot</th><th style={th}>Status</th><th style={th}>Ends</th><th style={th} /></tr></thead>
            <tbody>
              {bots.bots.map(b => (
                <tr key={b.botId} style={tr}>
                  <td style={td}>{b.botId}</td>
                  <td style={td}>
                    {b.status}
                    {b.detail && <div style={{ ...muted, fontSize: '0.8rem' }}>{b.detail}</div>}
                  </td>
                  <td style={td}>{new Date(b.endsAt).toLocaleTimeString()}</td>
                  <td style={td}>
                    {!OVER.has(b.status) && <button style={smallBtn} onClick={() => void stop(b.botId)}>Stop</button>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        ))}
    </>
  )
}

const subheading: CSSProperties = { fontSize: '1.1rem', fontWeight: 700, margin: '2rem 0 0' }
const headerRow: CSSProperties = { display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: '0.75rem', margin: '2rem 0 0.25rem' }
const note: CSSProperties = { margin: '0.25rem 0 0.75rem', fontSize: '0.875rem', opacity: 0.7 }
const muted: CSSProperties = { color: '#64748b' }
const errorText: CSSProperties = { color: '#dc2626', margin: '0.5rem 0' }
const okText: CSSProperties = { color: '#15803d', margin: '0.5rem 0' }
const table: CSSProperties = { width: '100%', borderCollapse: 'collapse', fontSize: '0.9rem' }
const th: CSSProperties = { textAlign: 'left', padding: '0.5rem 0.75rem', borderBottom: '2px solid #e2e8f0', color: '#64748b', fontWeight: 600 }
const tr: CSSProperties = { borderBottom: '1px solid #f1f5f9' }
const td: CSSProperties = { padding: '0.5rem 0.75rem', verticalAlign: 'middle' }
const panel: CSSProperties = { padding: '1rem', background: '#f8fafc', borderTop: '1px solid #e2e8f0', borderBottom: '2px solid #e2e8f0' }
const formGrid: CSSProperties = { display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(16rem, 1fr))', gap: '0.75rem 1rem' }
const field: CSSProperties = { display: 'flex', flexDirection: 'column', gap: '0.25rem' }
const fieldLabel: CSSProperties = { fontSize: '0.8rem', fontWeight: 600, color: '#475569' }
const inputStyle: CSSProperties = { fontSize: '0.9rem', padding: '0.4rem 0.6rem', borderRadius: 6, border: '1.5px solid #ccc', background: '#fff' }
const primaryBtn: CSSProperties = {
  padding: '0.5rem 1rem', borderRadius: 6, border: 'none', background: '#3b82f6', color: '#fff', cursor: 'pointer',
  fontFamily: 'system-ui, sans-serif', fontSize: '0.9rem', fontWeight: 600,
}
const secondaryBtn: CSSProperties = { ...primaryBtn, background: '#f1f5f9', color: '#1e293b', border: '1px solid #e2e8f0' }
const smallBtn: CSSProperties = { ...secondaryBtn, fontSize: '0.75rem', padding: '0.2rem 0.5rem' }
