import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { apiHeaders } from './apiHeaders'

// The admin Email tab (see .ai/plans/password-reset.md, step 1): is email set up, how many went this month, the last
// failure, and a test email. Server: Controllers/AdminEmailController.cs. Amazon SES is used when the server's secret
// has the AWS key; while SES is in its sandbox, a test only reaches an address verified in SES.

interface EmailStatus {
  configured: boolean
  from: string
  sentThisMonth: number
  failedThisMonth: number
  lastFailure: { at: string; kind: string; error: string } | null
}

export default function EmailTab({ serverUrl, token }: { serverUrl: string; token: string }) {
  const [status, setStatus] = useState<EmailStatus | 'loading' | { error: string }>('loading')
  const [to, setTo] = useState('')
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)

  const load = useCallback(async () => {
    try {
      const res = await fetch(`${serverUrl}/admin/email`, { headers: apiHeaders(token, 'web-admin') })
      if (!res.ok) { setStatus({ error: `HTTP ${res.status}` }); return }
      setStatus(await res.json() as EmailStatus)
    } catch (e) {
      setStatus({ error: e instanceof Error ? e.message : String(e) })
    }
  }, [serverUrl, token])

  useEffect(() => { void load() }, [load])

  async function sendTest(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setMessage(null)
    try {
      const res = await fetch(`${serverUrl}/admin/email/test`, {
        method: 'POST',
        headers: { ...apiHeaders(token, 'web-admin'), 'Content-Type': 'application/json' },
        body: JSON.stringify({ to: to.trim() }),
      })
      const body = await res.json().catch(() => ({})) as { error?: string; loggedOnly?: boolean }
      if (!res.ok) setMessage({ ok: false, text: `Not sent: ${body.error ?? `HTTP ${res.status}`}` })
      else if (body.loggedOnly) setMessage({ ok: true, text: 'No AWS key on this server, so it was written to the server log instead.' })
      else setMessage({ ok: true, text: `Sent to ${to.trim()}. Check the inbox, and the spam folder.` })
    } catch (e) {
      setMessage({ ok: false, text: e instanceof Error ? e.message : String(e) })
    } finally {
      setBusy(false)
      void load()
    }
  }

  return (
    <>
      <h2 style={subheading}>Email</h2>
      <p style={note}>
        Emails the server sends, such as password reset links. Only counts are kept, never who they went to.
      </p>
      {status === 'loading' && <p style={muted}>Loading…</p>}
      {typeof status === 'object' && 'error' in status && <p style={errorText}>Couldn't load: {status.error}</p>}
      {typeof status === 'object' && 'configured' in status && (
        <div style={panel}>
          <p style={line}>
            <strong>{status.configured ? 'Set up (Amazon SES)' : 'Not set up'}</strong>
            {!status.configured && <span style={hint}> · no AWS key in the server's secret, so nothing is really sent</span>}
          </p>
          <p style={line}>From: {status.from}</p>
          <p style={line}>
            This month: {status.sentThisMonth} sent
            {status.failedThisMonth > 0 && <span style={{ color: '#dc2626' }}> · {status.failedThisMonth} failed</span>}
          </p>
          {status.lastFailure && (
            <p style={line}>
              Last failure: {new Date(status.lastFailure.at).toLocaleString()} ({status.lastFailure.kind}):{' '}
              <span style={{ color: '#dc2626' }}>{status.lastFailure.error}</span>
            </p>
          )}
          <form style={form} onSubmit={event => { void sendTest(event) }}>
            <label style={field}>
              <span style={fieldLabel}>Send a test email to</span>
              <input style={input} type="email" value={to} onChange={e => setTo(e.target.value)} placeholder="you@example.com" />
            </label>
            <button style={primaryBtn} type="submit" disabled={busy || to.trim() === ''}>Send test</button>
          </form>
        </div>
      )}
      {message && <p style={message.ok ? okText : errorText}>{message.text}</p>}
    </>
  )
}

const subheading: React.CSSProperties = { fontSize: '1.1rem', fontWeight: 700, margin: 0 }
const note: React.CSSProperties = { margin: '0.25rem 0 0.75rem', fontSize: '0.875rem', opacity: 0.7 }
const muted: React.CSSProperties = { color: '#64748b' }
const errorText: React.CSSProperties = { color: '#dc2626', margin: '0.5rem 0' }
const okText: React.CSSProperties = { color: '#15803d', margin: '0.5rem 0' }
const line: React.CSSProperties = { margin: '0 0 0.5rem', fontSize: '0.9rem' }
const hint: React.CSSProperties = { fontSize: '0.8rem', color: '#64748b' }
const panel: React.CSSProperties = {
  padding: '1rem', background: '#f8fafc', borderTop: '1px solid #e2e8f0', borderBottom: '2px solid #e2e8f0', marginBottom: '0.5rem',
}
const form: React.CSSProperties = { display: 'flex', alignItems: 'flex-end', gap: '0.75rem', flexWrap: 'wrap', marginTop: '0.75rem' }
const field: React.CSSProperties = { display: 'flex', flexDirection: 'column', gap: '0.25rem', minWidth: '16rem' }
const fieldLabel: React.CSSProperties = { fontSize: '0.8rem', fontWeight: 600, color: '#475569' }
const input: React.CSSProperties = {
  fontSize: '0.9rem', padding: '0.4rem 0.6rem', borderRadius: 6, border: '1.5px solid #ccc', background: '#fff',
}
const primaryBtn: React.CSSProperties = {
  padding: '0.5rem 1rem', borderRadius: 6, border: 'none', background: '#3b82f6', color: '#fff', cursor: 'pointer',
  fontFamily: 'system-ui, sans-serif', fontSize: '0.9rem', fontWeight: 600,
}
