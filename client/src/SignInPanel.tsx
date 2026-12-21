import { useEffect, useState, type FormEvent } from 'react'
import { refreshAccount, register, signIn, signOut } from './auth.ts'
import { currentPagePath } from './accountRules.ts'
import { markAsked, readLastAsked, shouldAskForEmail } from './emailPrompt.ts'
import AddEmailForm from './AddEmailForm.tsx'
import CopyPasswordButton from './CopyPasswordButton.tsx'
import ForgotPasswordForm from './ForgotPasswordForm.tsx'
import { ACCOUNT_BLUE, initialsText } from './AccountButton.tsx'
import { useAuthSession } from './useAuthSession.ts'
import { bodyText, errorText, fieldLabel, heading, hint, input, linkButton, muted, primaryButton, primaryButtonDisabled, secondaryButton } from './accountFormStyles.ts'

interface Props {
  serverUrl: string
  onClose: () => void
  /** Leaves out "Create an account", for pages where a new account would be no use. */
  signInOnly?: boolean
}

type Mode = 'signIn' | 'register' | 'forgot'

const EMAIL_PATTERN = /^[^@\s]+@[^@\s]+\.[^@\s]+$/

// Opened from the small account icon in the map attribution. Never shown on its own: anonymous
// viewing is unchanged, this is only for people who choose to sign in or create an account.
export default function SignInPanel({ serverUrl, onClose, signInOnly }: Props) {
  const session = useAuthSession()
  const [mode, setMode] = useState<Mode>('signIn')
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [initials, setInitials] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  // "Add your email" / "Confirm your email", after signing in without a confirmed one (see .ai/plans/password-reset.md).
  const [askForEmail, setAskForEmail] = useState(false)

  // A link opened in another tab or browser can change this account's email behind our back; look again on opening.
  const signedInAs = session?.user.userId
  useEffect(() => {
    if (signedInAs) void refreshAccount(serverUrl)
  }, [signedInAs, serverUrl])

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (event.key === 'Escape') onClose()
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [onClose])

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError(null)
    const result = mode === 'signIn'
      ? await signIn(serverUrl, username, password)
      : await register(serverUrl, username, password, initials)
    setBusy(false)
    if (result.ok) {
      setPassword('')
      // Asked at most once a day, so "Not now" isn't nagged.
      const now = Date.now()
      if (shouldAskForEmail(result.session.user, readLastAsked(), now)) {
        markAsked(now)
        setAskForEmail(true)
      } else {
        onClose()
      }
    } else {
      setError(result.error)
    }
  }

  function switchMode(next: Mode) {
    setMode(next)
    setError(null)
  }

  const isRegister = mode === 'register'
  const validEmail = EMAIL_PATTERN.test(username.trim())
  const canSubmit = username.trim() !== '' && password !== '' && (!isRegister || (initials.trim().length === 2 && validEmail))

  return (
    <div style={overlay} onClick={onClose}>
      <div style={card} role="dialog" aria-modal="true" aria-label="Account" onClick={event => event.stopPropagation()}>
        {askForEmail && session ? (
          <AddEmailForm serverUrl={serverUrl} user={session.user} onDone={onClose} />
        ) : session ? (
          <>
            <h1 style={heading}>Signed in</h1>
            <p style={bodyText}>
              {session.user.displayName} <span style={muted}>({session.user.username})</span>
            </p>
            {session.user.needsEmail && (
              <button style={primaryButton} type="button" onClick={() => setAskForEmail(true)}>
                {session.user.email ? 'Confirm your email' : 'Add your email'}
              </button>
            )}
            <button style={secondaryButton} type="button" onClick={() => { void signOut(serverUrl); onClose() }}>
              Sign out
            </button>
            <button style={linkButton} type="button" onClick={onClose}>Close</button>
          </>
        ) : mode === 'forgot' ? (
          <ForgotPasswordForm
            serverUrl={serverUrl}
            initialEmail={username}
            returnTo={currentPagePath(window.location)}
            onBack={() => switchMode('signIn')}
          />
        ) : (
          <form style={form} onSubmit={event => { void handleSubmit(event) }}>
            <h1 style={heading}>{isRegister ? 'Create account' : 'Sign in'}</h1>
            {isRegister && (
              <p style={bodyText}>An account lets you follow runners from any device.</p>
            )}

            <label style={fieldLabel} htmlFor="dw-account-username">{isRegister ? 'Email address' : 'Username or email'}</label>
            <input
              id="dw-account-username"
              style={input}
              value={username}
              onChange={event => setUsername(event.target.value)}
              type={isRegister ? 'email' : 'text'}
              autoComplete={isRegister ? 'email' : 'username'}
              autoCapitalize="none"
              autoCorrect="off"
              spellCheck={false}
              autoFocus
            />
            {isRegister && username.trim() !== '' && !validEmail && (
              <span style={{ ...hint, color: '#dc2626' }}>Enter a valid email address.</span>
            )}

            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'baseline' }}>
              <label style={fieldLabel} htmlFor="dw-account-password">Password</label>
              {isRegister && <CopyPasswordButton value={password} />}
            </div>
            <input
              id="dw-account-password"
              style={input}
              type="password"
              value={password}
              onChange={event => setPassword(event.target.value)}
              autoComplete={isRegister ? 'new-password' : 'current-password'}
            />
            {isRegister && <span style={hint}>At least 8 characters.</span>}
            {!isRegister && (
              <button style={{ ...linkButton, alignSelf: 'flex-start', padding: 0 }} type="button" onClick={() => switchMode('forgot')}>
                Forgot your password?
              </button>
            )}

            {isRegister && (
              <>
                <label style={fieldLabel} htmlFor="dw-account-initials">Your initials</label>
                <div style={initialsRow}>
                  <input
                    id="dw-account-initials"
                    style={{ ...input, ...initialsInput }}
                    value={initials}
                    onChange={event => setInitials(event.target.value.slice(0, 2))}
                    maxLength={2}
                    autoComplete="off"
                    autoCapitalize="characters"
                    autoCorrect="off"
                    spellCheck={false}
                  />
                  {/* Preview of the signed-in account button: "??" until each initial is typed. */}
                  <span style={initialsPreview} aria-hidden="true">
                    <span style={initialsText}>{previewInitials(initials)}</span>
                  </span>
                </div>
                <span style={hint}>Two letters, shown on your account button.</span>
              </>
            )}

            {error && <p style={errorText} role="alert">{error}</p>}

            <button
              style={canSubmit && !busy ? primaryButton : { ...primaryButton, ...primaryButtonDisabled }}
              type="submit"
              disabled={!canSubmit || busy}
            >
              {busy ? 'Please wait…' : isRegister ? 'Create account' : 'Sign in'}
            </button>
            {!signInOnly && (
              <button style={linkButton} type="button" onClick={() => switchMode(isRegister ? 'signIn' : 'register')}>
                {isRegister ? 'I already have an account' : 'Create an account'}
              </button>
            )}
            <button style={linkButton} type="button" onClick={onClose}>Cancel</button>
          </form>
        )}
      </div>
    </div>
  )
}

// "ST" typed -> "ST"; "S" -> "S?"; nothing -> "??".
function previewInitials(value: string): string {
  const typed = value.trim().toUpperCase()
  return [typed[0] ?? '?', typed[1] ?? '?'].join('')
}

const overlay: React.CSSProperties = {
  position: 'fixed',
  inset: 0,
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'center',
  background: 'rgba(0,0,0,0.45)',
  zIndex: 11,
  padding: 16,
}

const card: React.CSSProperties = {
  background: '#fff',
  borderRadius: 8,
  padding: '1.25rem',
  display: 'flex',
  flexDirection: 'column',
  gap: '0.65rem',
  width: 'min(340px, 94vw)',
  boxShadow: '0 8px 32px rgba(0,0,0,0.25)',
  fontFamily: 'system-ui, sans-serif',
}

const form: React.CSSProperties = {
  display: 'flex',
  flexDirection: 'column',
  gap: '0.5rem',
}

const initialsRow: React.CSSProperties = {
  display: 'flex',
  alignItems: 'center',
  gap: 10,
}

const initialsInput: React.CSSProperties = {
  flex: 1,
  minWidth: 0,
  textTransform: 'uppercase',
}

// Same size, colour and corners as the signed-in AccountButton in the map's button column.
const initialsPreview: React.CSSProperties = {
  flex: 'none',
  width: 29,
  height: 29,
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'center',
  background: ACCOUNT_BLUE,
  borderRadius: 4,
  boxShadow: '0 0 0 2px rgba(0,0,0,0.1)',
}

