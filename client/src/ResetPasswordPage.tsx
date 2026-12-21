import { useEffect, useState, type FormEvent } from 'react'
import { checkPasswordResetLink, completePasswordReset } from './auth.ts'
import { passwordProblem, safeReturnPath } from './accountRules.ts'
import CopyPasswordButton from './CopyPasswordButton.tsx'
import ForgotPasswordForm from './ForgotPasswordForm.tsx'
import { page, card } from './cardPageStyles.ts'
import { bodyText, errorText, fieldLabel, heading, hint, input, linkButton, primaryButton, primaryButtonDisabled } from './accountFormStyles.ts'

// /reset-password#<token>: where the link in the reset email lands (see .ai/plans/password-reset.md). The token is
// after the # so it never reaches a server log or another site's referrer, and it's taken out of the address bar as
// soon as it's read. Saving signs them in and takes them back to the page they started from.

const REDIRECT_AFTER_MS = 1500

// The link's token comes out of the address bar as soon as it's read (so it isn't left in history or a bookmark), which
// means a refresh would lose it and show "expired" for a link that still works. So it's also kept for this tab only,
// and forgotten once the link is used up or dead.
const TOKEN_KEY = 'dotwatcher-reset-token'

function readToken(): string {
  const fromAddress = window.location.hash.replace(/^#/, '').trim()
  try {
    if (fromAddress) {
      sessionStorage.setItem(TOKEN_KEY, fromAddress)
      return fromAddress
    }
    return sessionStorage.getItem(TOKEN_KEY) ?? ''
  } catch {
    return fromAddress
  }
}

function forgetToken(): void {
  try { sessionStorage.removeItem(TOKEN_KEY) } catch { /* nothing to do */ }
}

type Step =
  | { kind: 'checking' }
  | { kind: 'form' }
  | { kind: 'saving' }
  | { kind: 'done'; returnTo: string }
  | { kind: 'expired' }

export default function ResetPasswordPage({ serverUrl }: { serverUrl: string }) {
  const [token] = useState(readToken)
  const [password, setPassword] = useState('')
  const [again, setAgain] = useState('')
  const [show, setShow] = useState(false)
  const [error, setError] = useState<string | null>(null)
  // The address the link was sent to, once the server has looked at it. Null when it couldn't say (offline).
  const [email, setEmail] = useState<string | null>(null)
  const [step, setStep] = useState<Step>(() => (token ? { kind: 'checking' } : { kind: 'expired' }))

  useEffect(() => {
    if (window.location.hash) {
      window.history.replaceState(null, '', `${window.location.pathname}${window.location.search}`)
    }
  }, [])

  // Look at the link first, so a used or expired one says so now rather than after a password has been typed. If the
  // server can't be reached, show the form anyway: saving will say what went wrong.
  useEffect(() => {
    if (!token) return
    let cancelled = false
    void (async () => {
      const result = await checkPasswordResetLink(serverUrl, token)
      if (cancelled) return
      if (result.ok) {
        setEmail(result.email)
        setStep({ kind: 'form' })
      } else if (result.reason === 'expired') {
        forgetToken()
        setStep({ kind: 'expired' })
      } else {
        setStep({ kind: 'form' })
      }
    })()
    return () => { cancelled = true }
  }, [serverUrl, token])

  useEffect(() => {
    if (step.kind !== 'done') return
    const timer = window.setTimeout(() => window.location.assign(step.returnTo), REDIRECT_AFTER_MS)
    return () => window.clearTimeout(timer)
  }, [step])

  const problem = passwordProblem(password, again)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    if (problem || step.kind === 'saving') return
    setStep({ kind: 'saving' })
    setError(null)
    const result = await completePasswordReset(serverUrl, token, password)
    if (result.ok) {
      forgetToken()
      setPassword('')
      setAgain('')
      setStep({ kind: 'done', returnTo: safeReturnPath(result.returnTo) })
    } else if (result.reason === 'expired') {
      forgetToken()
      setStep({ kind: 'expired' })
    } else {
      setError(result.error)
      setStep({ kind: 'form' })
    }
  }

  const type = show ? 'text' : 'password'
  const saving = step.kind === 'saving'

  return (
    <main style={page}>
      <div style={{ ...card, display: 'flex', flexDirection: 'column', gap: '0.65rem', textAlign: 'left' }}>
        {step.kind === 'checking' ? (
          <h1 style={heading}>Checking your link…</h1>
        ) : step.kind === 'done' ? (
          <>
            <h1 style={heading}>Password changed</h1>
            <p style={bodyText} role="status">You're signed in.</p>
            <button style={primaryButton} type="button" onClick={() => window.location.assign(step.returnTo)}>Continue</button>
          </>
        ) : step.kind === 'expired' ? (
          <>
            <h1 style={heading}>This link has expired</h1>
            <p style={bodyText}>Links work once, for an hour. Enter your email and we'll send a new one.</p>
            <ForgotPasswordForm serverUrl={serverUrl} returnTo={null} embedded onBack={() => window.location.assign('/')} backLabel="Go to DotWatcher" />
          </>
        ) : (
          <form style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem' }} onSubmit={event => { void handleSubmit(event) }}>
            <h1 style={heading}>Choose a new password</h1>
            {email && <p style={bodyText}>For {email}</p>}
            {/* Out of sight but present, so a password manager saves the new password against this address. */}
            {email && (
              <input
                type="email"
                name="username"
                autoComplete="username"
                value={email}
                readOnly
                tabIndex={-1}
                aria-hidden="true"
                style={{ position: 'absolute', width: 1, height: 1, opacity: 0, pointerEvents: 'none' }}
              />
            )}

            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'baseline' }}>
              <label style={fieldLabel} htmlFor="dw-reset-password">New password</label>
              <CopyPasswordButton value={password} />
            </div>
            <input
              id="dw-reset-password"
              style={input}
              type={type}
              value={password}
              onChange={event => setPassword(event.target.value)}
              autoComplete="new-password"
              autoFocus
            />

            <label style={fieldLabel} htmlFor="dw-reset-again">Type it again</label>
            <input
              id="dw-reset-again"
              style={input}
              type={type}
              value={again}
              onChange={event => setAgain(event.target.value)}
              autoComplete="new-password"
            />

            <label style={{ ...hint, display: 'flex', alignItems: 'center', gap: 6 }}>
              <input type="checkbox" checked={show} onChange={event => setShow(event.target.checked)} />
              Show passwords
            </label>

            {error && <p style={errorText} role="alert">{error}</p>}
            {problem && <p style={{ ...hint, textAlign: 'center', margin: 0 }}>{problem}</p>}

            <button
              style={!problem && !saving ? primaryButton : { ...primaryButton, ...primaryButtonDisabled }}
              type="submit"
              disabled={!!problem || saving}
            >
              {saving ? 'Saving…' : 'Save password'}
            </button>
            <button style={linkButton} type="button" onClick={() => window.location.assign('/')}>Cancel</button>
          </form>
        )}
      </div>
    </main>
  )
}
