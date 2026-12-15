import { useEffect, useState, type CSSProperties } from 'react'
import { APP_STORE_URL } from './appStore.ts'
import { page, card, icon, headline, body, codeStyle, storeLink, badge } from './cardPageStyles.ts'

interface Props {
  code: string
  serverUrl: string
}

// Shown at /join/{code} when the iOS app didn't claim the link (app not installed, or the link was
// opened on a desktop/Android device). iOS devices with the app never see this page.
export default function JoinPage({ code, serverUrl }: Props) {
  // A race's join code can't be used to watch (see .ai/plans/scan-and-run.md, step 3), so the "watch live" link only
  // shows once the server says this code can. Family watch with the race's watch code, which a runner shares.
  const [canWatch, setCanWatch] = useState(false)
  useEffect(() => {
    let cancelled = false
    fetch(`${serverUrl}/session-invites/${encodeURIComponent(code)}`)
      .then(res => (res.ok ? res.json() as Promise<{ canWatch?: boolean }> : null))
      // An older server doesn't say, and its codes all watch.
      .then(info => { if (!cancelled && info) setCanWatch(info.canWatch !== false) })
      .catch(() => undefined)
    return () => { cancelled = true }
  }, [serverUrl, code])

  return (
    <main style={page}>
      <div style={card}>
        <img src="/landing/assets/app-icon.png" alt="" style={icon} />
        <h1 style={headline}>You're invited to a session</h1>
        <p style={body}>Open the Dot Watcher app and enter this invite code:</p>
        <p style={codeStyle} aria-label={`Invite code ${code.split('').join(' ')}`}>{code}</p>
        <a href={APP_STORE_URL} target="_blank" rel="noopener" style={storeLink}>
          <img src="/landing/assets/app-store-badge.svg" alt="Download on the App Store" style={badge} />
        </a>
        {canWatch && (
          <p style={watchText}>
            Just want to watch? <a href={`/code/${code}`} style={watchLink}>Watch live on the web</a>
          </p>
        )}
      </div>
    </main>
  )
}

const watchText: CSSProperties = {
  margin: '24px 0 0',
  fontSize: 14,
  color: '#5B5D68',
}

const watchLink: CSSProperties = {
  color: '#2f80f5',
  fontWeight: 600,
}
