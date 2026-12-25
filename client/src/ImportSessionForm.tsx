import { useState, type FormEvent } from 'react'
import { apiHeaders } from './apiHeaders'

// Imports an NDJSON recording as a new session (in the admin Groups tab).
export default function ImportSessionForm({ serverUrl, token, onImported, onCancel }: {
  serverUrl: string
  token: string
  onImported: () => void
  onCancel: () => void
}) {
  const [importSessionName, setImportSessionName] = useState('')
  const [importOwnerName, setImportOwnerName] = useState('dw-demo')
  const [importFile, setImportFile] = useState<File | null>(null)
  const [importing, setImporting] = useState(false)
  const [error, setError] = useState<string | null>(null)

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

      onImported()
    } catch {
      setError('Network error.')
    } finally {
      setImporting(false)
    }
  }

  return (
    <>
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
        <button style={secondaryBtn} type="button" onClick={() => onCancel()}>
          Cancel
        </button>
      </form>
      {error && <p style={errorText}>{error}</p>}
    </>
  )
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
const errorText: React.CSSProperties = {
  color: '#dc2626',
  marginBottom: '1rem',
  whiteSpace: 'pre-line',
}
