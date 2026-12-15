import { useEffect, useState, type CSSProperties } from 'react'
import { apiHeaders } from './apiHeaders'

interface Props {
  serverUrl: string
  token: string
  sessionId: string
  sessionName: string
  inviteCode: string
  ownerDisplayName: string
  /** "number" asks entrants for their number; anything else, their initials. */
  shownBy?: string
  allowGuests?: boolean
  onClose: () => void
}

/**
 * A race's printable poster (.ai/plans/scan-and-run.md, step 5), opened from the admin page's Groups tab: the join QR
 * code (from the server, as an SVG of the group's /join/ link), the join code, the race's name and three steps. Never
 * the watch code. Covers the page; the browser's Print (or Save as PDF for a print shop) gives just the poster, on one
 * A4 page.
 */
export default function RacePoster({
  serverUrl, token, sessionId, sessionName, inviteCode, ownerDisplayName, shownBy, allowGuests, onClose,
}: Props) {
  const [qrUrl, setQrUrl] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let objectUrl: string | null = null
    let cancelled = false
    const web = encodeURIComponent(window.location.origin)
    fetch(`${serverUrl}/admin/groups/${sessionId}/poster-qr?webBaseUrl=${web}`, { headers: apiHeaders(token, 'web-admin') })
      .then(res => (res.ok ? res.blob() : Promise.reject(new Error(`HTTP ${res.status}`))))
      .then(blob => {
        if (cancelled) return
        objectUrl = URL.createObjectURL(blob)
        setQrUrl(objectUrl)
      })
      .catch(e => { if (!cancelled) setError(e instanceof Error ? e.message : String(e)) })
    return () => {
      cancelled = true
      if (objectUrl) URL.revokeObjectURL(objectUrl)
    }
  }, [serverUrl, token, sessionId])

  const asksForNumber = shownBy === 'number'

  return (
    <div style={overlay} className="dw-poster-overlay">
      <style>{printStyles}</style>
      <div style={toolbar} className="dw-poster-toolbar">
        <button type="button" style={toolbarButton} onClick={() => window.print()} disabled={!qrUrl}>Print</button>
        <button type="button" style={toolbarButton} onClick={onClose}>Close</button>
        <span style={toolbarHint}>Print, or Save as PDF for a print shop. One A4 page.</span>
      </div>
      <div style={poster} className="dw-poster">
        <div style={band} />
        <h1 style={title}>{sessionName}</h1>
        <p style={organiser}>Organised by {ownerDisplayName}</p>
        <div style={qrBox}>
          {qrUrl
            ? <img src={qrUrl} alt={`QR code to join ${sessionName}`} style={qrImage} />
            : <p style={qrPlaceholder}>{error ? `Couldn't make the QR code (${error}).` : 'Making the QR code…'}</p>}
        </div>
        <p style={codeLine}>Code <b style={code}>{inviteCode}</b></p>
        <ol style={steps}>
          <li>Scan with your phone&rsquo;s camera</li>
          <li>{asksForNumber ? 'Enter your number' : 'Type your initials'}</li>
          <li>Press Go</li>
        </ol>
        <p style={footer}>Let your family follow you.{allowGuests ? ' No account needed.' : ''}</p>
      </div>
    </div>
  )
}

// Only the poster prints, filling an A4 page.
const printStyles = `
@media print {
  @page { size: A4; margin: 12mm; }
  body * { visibility: hidden !important; }
  .dw-poster, .dw-poster * { visibility: visible !important; }
  .dw-poster-overlay { position: static !important; background: none !important; padding: 0 !important; overflow: visible !important; }
  .dw-poster { position: absolute !important; left: 0; top: 0; width: 100% !important; box-shadow: none !important; margin: 0 !important; }
  .dw-poster-toolbar { display: none !important; }
}
`

const NAVY = '#1F3350'
const ORANGE = '#F28C28'
const CREAM = '#F6F1E4'
const mono = '"Space Mono", ui-monospace, Menlo, monospace'

const overlay: CSSProperties = {
  position: 'fixed', inset: 0, zIndex: 1000, overflow: 'auto', background: 'rgba(20,21,26,.55)', padding: '1rem',
}

const toolbar: CSSProperties = {
  display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap', maxWidth: '180mm', margin: '0 auto 0.75rem',
}

const toolbarButton: CSSProperties = { padding: '0.45rem 1rem', fontSize: '0.95rem', cursor: 'pointer' }

const toolbarHint: CSSProperties = { color: '#fff', fontSize: '0.85rem' }

const poster: CSSProperties = {
  boxSizing: 'border-box', maxWidth: '180mm', margin: '0 auto', background: CREAM, color: NAVY,
  padding: '0 14mm 14mm', boxShadow: '0 4px 20px rgba(0,0,0,.25)', textAlign: 'center',
  fontFamily: '-apple-system, BlinkMacSystemFont, "SF Pro Text", system-ui, sans-serif',
}

const band: CSSProperties = { height: '10mm', background: ORANGE, margin: '0 -14mm 10mm' }

const title: CSSProperties = {
  margin: 0, fontFamily: mono, fontWeight: 700, fontSize: '30pt', lineHeight: 1.05, letterSpacing: '-0.02em',
  overflowWrap: 'anywhere',
}

const organiser: CSSProperties = { margin: '3mm 0 0', fontSize: '13pt' }

const qrBox: CSSProperties = { margin: '10mm auto 0', width: '95mm', height: '95mm', background: '#fff', padding: '4mm' }

const qrImage: CSSProperties = { width: '100%', height: '100%', display: 'block', imageRendering: 'pixelated' }

const qrPlaceholder: CSSProperties = { margin: 0, paddingTop: '40mm', color: '#5B5D68' }

const codeLine: CSSProperties = { margin: '6mm 0 0', fontSize: '16pt' }

const code: CSSProperties = { fontFamily: mono, letterSpacing: '0.1em', fontSize: '22pt' }

const steps: CSSProperties = {
  display: 'inline-block', textAlign: 'left', margin: '8mm 0 0', paddingLeft: '8mm', fontSize: '17pt', lineHeight: 1.6,
}

const footer: CSSProperties = { margin: '10mm 0 0', fontFamily: mono, fontWeight: 700, fontSize: '15pt' }
