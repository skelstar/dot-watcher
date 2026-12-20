import { useState, type FormEvent } from 'react'
import { addEmail } from './auth.ts'
import { isEmailAddress } from './accountRules.ts'
import type { AuthUser } from './authStorage.ts'
import { bodyText, errorText, fieldLabel, heading, input, linkButton, primaryButton, primaryButtonDisabled, secondaryButton } from './accountFormStyles.ts'

interface Props {
  serverUrl: string
  user: AuthUser
  /** Called when they're finished: after the link is sent and they tap Close, or when they tap Not now. */
  onDone: () => void
}

// "Add your email" (or "Confirm your email" when the address is already on file but unconfirmed, such as an email
// username). Without a confirmed address a forgotten password can't be reset. Sending the link is one tap.
export default function AddEmailForm({ serverUrl, user, onDone }: Props) {
  const onFile = user.email ?? ''
  const [email, setEmail] = useState(onFile)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [sentTo, setSentTo] = useState<string | null>(null)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError(null)
    const result = await addEmail(serverUrl, email)
    setBusy(false)
    if (result.ok) setSentTo(result.email)
    else setError(result.error)
  }

  const canSubmit = isEmailAddress(email)

  if (sentTo) {
    return (
      <>
        <h1 style={heading}>Check your email</h1>
        <p style={bodyText} role="status">
          We've sent a link to {sentTo}. Open it to finish. It works for 24 hours.
        </p>
        <button style={secondaryButton} type="button" onClick={onDone}>Close</button>
      </>
    )
  }

  return (
    <form style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem' }} onSubmit={event => { void handleSubmit(event) }}>
      <h1 style={heading}>{onFile ? 'Confirm your email' : 'Add your email'}</h1>
      <p style={bodyText}>So you can reset your password if you forget it.</p>

      <label style={fieldLabel} htmlFor="dw-add-email">Email address</label>
      <input
        id="dw-add-email"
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
        {busy ? 'Please wait…' : 'Send confirmation link'}
      </button>
      <button style={linkButton} type="button" onClick={onDone}>Not now</button>
    </form>
  )
}
