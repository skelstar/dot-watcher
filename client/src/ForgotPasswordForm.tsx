import { useState, type FormEvent } from 'react'
import { requestPasswordReset } from './auth.ts'
import { isEmailAddress } from './accountRules.ts'
import { bodyText, errorText, fieldLabel, heading, input, linkButton, primaryButton, primaryButtonDisabled } from './accountFormStyles.ts'

interface Props {
  serverUrl: string
  /** Filled in from what they'd already typed, when it looks like an email address. */
  initialEmail?: string
  /** The page to come back to after the new password is saved (a path on this site), or null for the start page. */
  returnTo: string | null
  /** Shown under the form; leave out for none. */
  onBack?: () => void
  backLabel?: string
  /** Inside a page that already has its own heading (the "link expired" page): leaves out this form's heading and intro. */
  embedded?: boolean
}

// "Forgot your password?": one email field. The reply is always the same, whether or not that address has an account,
// so nobody can use it to find out who is signed up (the server does the same).
export default function ForgotPasswordForm({ serverUrl, initialEmail = '', returnTo, onBack, backLabel = 'Back to sign in', embedded = false }: Props) {
  const [email, setEmail] = useState(isEmailAddress(initialEmail) ? initialEmail.trim() : '')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [sent, setSent] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError(null)
    const result = await requestPasswordReset(serverUrl, email, returnTo)
    setBusy(false)
    if (result.ok) setSent(true)
    else setError(result.error)
  }

  const canSubmit = isEmailAddress(email)

  if (sent) {
    return (
      <>
        {!embedded && <h1 style={heading}>Check your email</h1>}
        <p style={bodyText} role="status">
          If that email has an account, we've sent a link to it. It works for an hour.
        </p>
        {onBack && <button style={linkButton} type="button" onClick={onBack}>{backLabel}</button>}
      </>
    )
  }

  return (
    <form style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem' }} onSubmit={event => { void handleSubmit(event) }}>
      {!embedded && <h1 style={heading}>Reset your password</h1>}
      {!embedded && <p style={bodyText}>Enter the email you use for DotWatcher and we'll send you a link.</p>}

      <label style={fieldLabel} htmlFor="dw-forgot-email">Email address</label>
      <input
        id="dw-forgot-email"
        style={input}
        type="email"
        value={email}
        onChange={event => setEmail(event.target.value)}
        autoComplete="email"
        autoCapitalize="none"
        autoCorrect="off"
        spellCheck={false}
        autoFocus
      />

      {error && <p style={errorText} role="alert">{error}</p>}

      <button
        style={canSubmit && !busy ? primaryButton : { ...primaryButton, ...primaryButtonDisabled }}
        type="submit"
        disabled={!canSubmit || busy}
      >
        {busy ? 'Please wait…' : 'Send link'}
      </button>
      {onBack && <button style={linkButton} type="button" onClick={onBack}>{backLabel}</button>}
    </form>
  )
}
