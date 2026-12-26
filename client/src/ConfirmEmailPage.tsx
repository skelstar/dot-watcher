import { useEffect, useState } from 'react'
import { confirmEmail, refreshAccount } from './auth.ts'
import { page, card, headline, body } from './cardPageStyles.ts'
import { primaryButton } from './accountFormStyles.ts'

// /confirm-email#<token>: where the link in the confirmation email lands (see .ai/plans/password-reset.md). The link
// works once, so the token is used a single time even though React may run the effect twice in development, and it's
// taken out of the address bar as soon as it's read. Opened in any browser: signing in isn't needed.

type Step =
  | { kind: 'working' }
  | { kind: 'done'; email: string }
  | { kind: 'problem'; title: string; message: string }

const used = new Set<string>()

function readToken(): string {
  return window.location.hash.replace(/^#/, '').trim()
}

export default function ConfirmEmailPage({ serverUrl }: { serverUrl: string }) {
  // Read before the effect takes the token out of the address bar, so a second run of the effect still has it.
  const [token] = useState(readToken)
  const [step, setStep] = useState<Step>({ kind: 'working' })

  useEffect(() => {
    if (window.location.hash) {
      window.history.replaceState(null, '', `${window.location.pathname}${window.location.search}`)
    }
    if (!token) {
      setStep(expired())
      return
    }
    if (used.has(token)) return
    used.add(token)

    void (async () => {
      const result = await confirmEmail(serverUrl, token)
      if (result.ok) {
        setStep({ kind: 'done', email: result.email })
        // If this browser is signed in, it stops asking for an email.
        await refreshAccount(serverUrl)
      } else if (result.reason === 'expired') {
        setStep(expired())
      } else {
        setStep({ kind: 'problem', title: "Couldn't confirm your email", message: result.error })
      }
    })()
  }, [serverUrl, token])

  return (
    <main style={page}>
      <div style={card}>
        {step.kind === 'working' && <h1 style={headline}>Confirming your email…</h1>}
        {step.kind === 'done' && (
          <>
            <h1 style={headline}>Email confirmed</h1>
            <p style={body} role="status">{step.email} is now on your DotWatcher account. If you forget your password, you can reset it from the sign-in screen.</p>
            <a href="/" style={{ ...primaryButton, display: 'inline-block', textDecoration: 'none' }}>Go to DotWatcher</a>
          </>
        )}
        {step.kind === 'problem' && (
          <>
            <h1 style={headline}>{step.title}</h1>
            <p style={body} role="alert">{step.message}</p>
            <a href="/" style={{ ...primaryButton, display: 'inline-block', textDecoration: 'none' }}>Go to DotWatcher</a>
          </>
        )}
      </div>
    </main>
  )
}

function expired(): Step {
  return {
    kind: 'problem',
    title: 'This link has expired',
    message: "Links work once, for 24 hours. Sign in on DotWatcher and choose \"Confirm your email\" to get a new one.",
  }
}
