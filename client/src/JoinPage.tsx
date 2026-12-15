import { useEffect, useState, type CSSProperties } from 'react'
import { APP_STORE_URL } from './appStore.ts'

interface Props {
  code: string
  serverUrl: string
}

// The Play Store page. A race's link passes the group's code through as the install referrer, which the Android app
// reads on its first launch (.ai/plans/scan-and-run.md, step 5).
const PLAY_STORE_URL = 'https://play.google.com/store/apps/details?id=nz.skelstar.dotwatcher'

interface InviteInfo {
  sessionName: string
  ownerDisplayName: string
  ended?: boolean
  allowGuests?: boolean
  canWatch?: boolean
}

type Platform = 'ios' | 'android' | 'other'

function platform(): Platform {
  const ua = navigator.userAgent
  // iPadOS reports itself as a Mac; a touch screen gives it away.
  if (/iPhone|iPad|iPod/.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1)) return 'ios'
  if (/Android/.test(ua)) return 'android'
  return 'other'
}

/**
 * Shown at /join/{code} when the app didn't open the link: it isn't installed, or the phone's camera opened the
 * poster's QR code in the browser (.ai/plans/scan-and-run.md, step 5). The App Store can't pass the code to a new
 * install, so tapping it copies the link first, for the app's Paste on its first launch, and "Installed? Open in the
 * app" opens the join sheet with the code once it is. The Play Store passes the code itself.
 */
export default function JoinPage({ code, serverUrl }: Props) {
  const [info, setInfo] = useState<InviteInfo | null>(null)
  const [copied, setCopied] = useState(false)
  const device = platform()
  const joinLink = `${window.location.origin}/join/${code}`

  useEffect(() => {
    let cancelled = false
    fetch(`${serverUrl}/session-invites/${encodeURIComponent(code)}`)
      .then(res => (res.ok ? res.json() as Promise<InviteInfo> : null))
      .then(found => { if (!cancelled && found) setInfo(found) })
      .catch(() => undefined)
    return () => { cancelled = true }
  }, [serverUrl, code])

  // Copies the link for the app's Paste, then goes to the App Store. Copying can be refused (an older browser, say);
  // the code is on the page to type, so the App Store opens either way.
  async function openAppStore(event: React.MouseEvent<HTMLAnchorElement>) {
    event.preventDefault()
    try {
      await navigator.clipboard.writeText(joinLink)
      setCopied(true)
    } catch {
      // Nothing to do: the code is shown below.
    }
    window.location.assign(APP_STORE_URL)
  }

  const playUrl = `${PLAY_STORE_URL}&referrer=${encodeURIComponent(`code=${code}`)}`
  // An older server doesn't say, and its codes all watch.
  const canWatch = info?.canWatch !== false

  return (
    <main style={page}>
      <style>{fonts}</style>
      <div style={column}>
        <div style={sign}>
          <h1 style={signTitle}>{info?.sessionName ?? 'Join a group'}</h1>
          {info?.ownerDisplayName && <div style={signLine}>Organised by {info.ownerDisplayName}</div>}
        </div>

        {info?.ended ? (
          <p style={endedText}>This group has ended, so it can't be joined any more.</p>
        ) : (
          <>
            <div style={stores}>
              {device !== 'android' && (
                <a href={APP_STORE_URL} onClick={openAppStore} style={storeLink}>
                  <img src="/landing/assets/app-store-badge.svg" alt="Download on the App Store" style={badge} />
                </a>
              )}
              {device !== 'ios' && (
                <a href={playUrl} style={storeLink}>
                  <img src="/landing/assets/google-play-badge.png" alt="Get it on Google Play" style={playBadge} />
                </a>
              )}
            </div>
            {copied && <p style={copiedText} role="status">&#10003; Group code copied. In the app, tap Paste.</p>}
            {device !== 'other' && (
              <a href={`dotwatcher://join/${code}`} style={openButton}>Installed? Open in the app</a>
            )}
            <p style={enterText}>
              Or enter <b style={codeText} aria-label={`code ${code.split('').join(' ')}`}>{code}</b> in the app.
            </p>
          </>
        )}

        <section style={family}>
          <h2 style={familyTitle}>Let your family follow you</h2>
          <p style={familyText}>Join in the app, then send them a link. They can watch your dot live.</p>
          {info?.allowGuests && <p style={familyStrong}>No email or password needed.</p>}
          {canWatch && !info?.ended && (
            <p style={watchText}>
              Just want to watch? <a href={`/code/${code}`} style={watchLink}>Watch live on the web</a>
            </p>
          )}
        </section>
      </div>
    </main>
  )
}

// The landing page's sign look (DESIGN.md, web): cream ground, navy sign with an orange band, Space Mono titles.
const NAVY = '#1F3350'
const SAND = '#F2EFE4'
const ORANGE = '#F28C28'
const CREAM = '#F6F1E4'
const mono = '"Space Mono", ui-monospace, Menlo, monospace'

const fonts = `
@font-face { font-family: "Space Mono"; font-weight: 700; font-display: swap; src: url("/landing/fonts/space-mono-700-latin.woff2") format("woff2"); }
@font-face { font-family: "Space Mono"; font-weight: 400; font-display: swap; src: url("/landing/fonts/space-mono-400-latin.woff2") format("woff2"); }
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
  fontFamily: mono,
  fontWeight: 700,
  fontSize: 32,
  lineHeight: 1.05,
  letterSpacing: '-0.03em',
  overflowWrap: 'anywhere',
}

const signLine: CSSProperties = { marginTop: 8, fontSize: 15 }

const stores: CSSProperties = { display: 'flex', gap: 12, justifyContent: 'center', flexWrap: 'wrap', marginTop: 20 }

const storeLink: CSSProperties = { display: 'inline-block', lineHeight: 0 }

const badge: CSSProperties = { height: 52, display: 'block' }

const playBadge: CSSProperties = { height: 52, display: 'block' }

const copiedText: CSSProperties = { margin: '10px 0 0', textAlign: 'center', fontSize: 15, fontWeight: 600, color: '#2E9E5B' }

const openButton: CSSProperties = {
  display: 'block',
  marginTop: 14,
  padding: '14px 0',
  border: `2px solid ${NAVY}`,
  textAlign: 'center',
  fontWeight: 700,
  fontSize: 17,
  color: NAVY,
  textDecoration: 'none',
}

const enterText: CSSProperties = { margin: '12px 0 0', textAlign: 'center', fontSize: 15 }

const codeText: CSSProperties = { fontFamily: mono, letterSpacing: '0.08em', userSelect: 'all' }

const endedText: CSSProperties = { margin: '20px 0 0', fontSize: 17, fontWeight: 600 }

const family: CSSProperties = { marginTop: 28, borderTop: '1px solid rgba(31,51,80,.18)', paddingTop: 20 }

const familyTitle: CSSProperties = { margin: 0, fontFamily: mono, fontWeight: 700, fontSize: 24, lineHeight: 1.1 }

const familyText: CSSProperties = { margin: '10px 0 0', fontSize: 17, lineHeight: 1.45 }

const familyStrong: CSSProperties = { margin: '8px 0 0', fontSize: 17, fontWeight: 600 }

const watchText: CSSProperties = { margin: '16px 0 0', fontSize: 14 }

const watchLink: CSSProperties = { color: NAVY, fontWeight: 600 }
