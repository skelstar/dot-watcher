import { apiHeaders } from './apiHeaders.ts'
import { clearSession, isAuthSession, readSession, writeSession, type AuthSession } from './authStorage.ts'

export type AuthResult = { ok: true; session: AuthSession } | { ok: false; error: string }

const GENERIC_ERROR = 'Something went wrong. Please try again.'

// Posts credentials to /auth/login or /auth/register (both answer with the same AuthResponse) and
// stores the result. `statusMessages` maps the statuses worth a specific message; a 400 falls back to
// the server's own validation text (e.g. "Password must be at least 8 characters.").
async function postCredentials(
  serverUrl: string,
  path: '/auth/login' | '/auth/register',
  body: Record<string, string>,
  statusMessages: Record<number, string>,
  fetchImpl: typeof fetch,
): Promise<AuthResult> {
  let response: Response
  try {
    response = await fetchImpl(`${serverUrl}${path}`, {
      method: 'POST',
      // null = explicitly anonymous: a stale stored token must not ride along on a login.
      headers: { ...apiHeaders(null), 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    })
  } catch {
    return { ok: false, error: "Couldn't reach the server. Check your connection." }
  }

  if (!response.ok) {
    let serverError: string | null = null
    if (response.status === 400) {
      try {
        const data = await response.json() as { error?: unknown }
        if (typeof data.error === 'string') serverError = data.error
      } catch { /* no usable body */ }
    }
    return { ok: false, error: statusMessages[response.status] ?? serverError ?? GENERIC_ERROR }
  }

  let data: unknown
  try {
    data = await response.json()
  } catch {
    return { ok: false, error: GENERIC_ERROR }
  }
  if (!isAuthSession(data)) return { ok: false, error: GENERIC_ERROR }

  writeSession(data)
  return { ok: true, session: data }
}

export function signIn(
  serverUrl: string,
  username: string,
  password: string,
  fetchImpl: typeof fetch = fetch,
): Promise<AuthResult> {
  return postCredentials(
    serverUrl,
    '/auth/login',
    { username: username.trim(), password },
    {
      401: 'Wrong username or password.',
      429: 'Too many failed attempts. Please try again later.',
    },
    fetchImpl,
  )
}

export function register(
  serverUrl: string,
  username: string,
  password: string,
  displayName: string,
  fetchImpl: typeof fetch = fetch,
): Promise<AuthResult> {
  return postCredentials(
    serverUrl,
    '/auth/register',
    { username: username.trim(), password, displayName: displayName.trim() },
    { 409: 'That username is already taken.' },
    fetchImpl,
  )
}

// Signs out locally first so the UI never waits on the network, then revokes the token server-side
// on a best-effort basis (an unreachable server just leaves it to expire).
export async function signOut(serverUrl: string, fetchImpl: typeof fetch = fetch): Promise<void> {
  const session = readSession()
  clearSession()
  if (!session) return
  try {
    await fetchImpl(`${serverUrl}/auth/logout`, {
      method: 'POST',
      headers: apiHeaders(session.accessToken),
    })
  } catch { /* best effort */ }
}

// ---- Password reset and email confirmation (see .ai/plans/password-reset.md) ----

const NETWORK_ERROR = "Couldn't reach the server. Check your connection."

async function readJson(response: Response): Promise<Record<string, unknown>> {
  try {
    const data: unknown = await response.json()
    return typeof data === 'object' && data !== null ? data as Record<string, unknown> : {}
  } catch {
    return {}
  }
}

export type ResetRequestResult = { ok: true } | { ok: false; error: string }

// "Forgot your password?": the server answers 202 whether or not an account has the address, so a success here means
// only "asked". `returnTo` is the page to come back to afterwards; the server keeps it and checks it.
export async function requestPasswordReset(
  serverUrl: string,
  email: string,
  returnTo: string | null,
  fetchImpl: typeof fetch = fetch,
): Promise<ResetRequestResult> {
  let response: Response
  try {
    response = await fetchImpl(`${serverUrl}/auth/password-reset`, {
      method: 'POST',
      headers: { ...apiHeaders(null), 'Content-Type': 'application/json' },
      body: JSON.stringify({ email: email.trim(), returnTo }),
    })
  } catch {
    return { ok: false, error: NETWORK_ERROR }
  }
  if (response.status === 202) return { ok: true }
  if (response.status === 400) return { ok: false, error: 'Enter a valid email address.' }
  return { ok: false, error: GENERIC_ERROR }
}

export type ResetLinkCheck =
  | { ok: true; email: string }
  | { ok: false; reason: 'expired' | 'failed'; error: string }

// Looks at a reset link without using it, so the page can say "expired" before it asks for a new password, and knows
// whose account it is for (a password manager saves the new password against that address).
export async function checkPasswordResetLink(
  serverUrl: string,
  token: string,
  fetchImpl: typeof fetch = fetch,
): Promise<ResetLinkCheck> {
  let response: Response
  try {
    response = await fetchImpl(`${serverUrl}/auth/password-reset/check`, {
      method: 'POST',
      headers: { ...apiHeaders(null), 'Content-Type': 'application/json' },
      body: JSON.stringify({ token }),
    })
  } catch {
    return { ok: false, reason: 'failed', error: NETWORK_ERROR }
  }
  if (response.status === 410) return { ok: false, reason: 'expired', error: 'This link has expired, or has already been used.' }
  const data = await readJson(response)
  if (!response.ok || typeof data.email !== 'string') return { ok: false, reason: 'failed', error: GENERIC_ERROR }
  return { ok: true, email: data.email }
}

export type PasswordResetResult =
  | { ok: true; session: AuthSession; returnTo: string | null }
  | { ok: false; reason: 'expired' | 'rejected' | 'failed'; error: string }

// Uses the link's token to set the new password. On success the reply is a sign-in, which is stored.
export async function completePasswordReset(
  serverUrl: string,
  token: string,
  password: string,
  fetchImpl: typeof fetch = fetch,
): Promise<PasswordResetResult> {
  let response: Response
  try {
    response = await fetchImpl(`${serverUrl}/auth/password-reset/complete`, {
      method: 'POST',
      headers: { ...apiHeaders(null), 'Content-Type': 'application/json' },
      body: JSON.stringify({ token, password }),
    })
  } catch {
    return { ok: false, reason: 'failed', error: NETWORK_ERROR }
  }

  if (response.status === 410) {
    return { ok: false, reason: 'expired', error: 'This link has expired, or has already been used.' }
  }
  const data = await readJson(response)
  if (response.status === 400) {
    return { ok: false, reason: 'rejected', error: typeof data.error === 'string' ? data.error : 'Choose a longer password.' }
  }
  if (!response.ok || !isAuthSession(data)) return { ok: false, reason: 'failed', error: GENERIC_ERROR }

  // Keep only what a sign-in stores (the reply also carries returnTo).
  const session: AuthSession = { accessToken: data.accessToken, expiresAt: data.expiresAt, user: data.user }
  writeSession(session)
  return { ok: true, session, returnTo: typeof data.returnTo === 'string' ? data.returnTo : null }
}

export type ConfirmEmailResult =
  | { ok: true; email: string }
  | { ok: false; reason: 'expired' | 'taken' | 'failed'; error: string }

// Uses the link in a confirmation email. Needs no sign-in: the link may be opened in any browser.
export async function confirmEmail(
  serverUrl: string,
  token: string,
  fetchImpl: typeof fetch = fetch,
): Promise<ConfirmEmailResult> {
  let response: Response
  try {
    response = await fetchImpl(`${serverUrl}/auth/confirm-email`, {
      method: 'POST',
      headers: { ...apiHeaders(null), 'Content-Type': 'application/json' },
      body: JSON.stringify({ token }),
    })
  } catch {
    return { ok: false, reason: 'failed', error: NETWORK_ERROR }
  }

  if (response.status === 410) return { ok: false, reason: 'expired', error: 'This link has expired, or has already been used.' }
  if (response.status === 409) return { ok: false, reason: 'taken', error: 'Another account already uses that email address.' }
  const data = await readJson(response)
  if (!response.ok || typeof data.email !== 'string') return { ok: false, reason: 'failed', error: GENERIC_ERROR }
  return { ok: true, email: data.email }
}

export type AddEmailResult = { ok: true; email: string; confirmed: boolean } | { ok: false; error: string }

// Adds an email address to the signed-in account and has the server send the confirmation link.
export async function addEmail(
  serverUrl: string,
  email: string,
  fetchImpl: typeof fetch = fetch,
): Promise<AddEmailResult> {
  const session = readSession()
  if (!session) return { ok: false, error: 'Sign in first.' }

  let response: Response
  try {
    response = await fetchImpl(`${serverUrl}/me/email`, {
      method: 'POST',
      headers: { ...apiHeaders(session.accessToken), 'Content-Type': 'application/json' },
      body: JSON.stringify({ email: email.trim() }),
    })
  } catch {
    return { ok: false, error: NETWORK_ERROR }
  }

  const data = await readJson(response)
  if (response.ok) {
    return { ok: true, email: typeof data.email === 'string' ? data.email : email.trim(), confirmed: data.confirmed === true }
  }
  switch (response.status) {
    case 400: return { ok: false, error: 'Enter a valid email address.' }
    case 401: return { ok: false, error: 'Your sign-in has expired. Sign in again.' }
    case 409:
      if (data.reason === 'email_taken') return { ok: false, error: 'Another account already uses that email address.' }
      if (data.reason === 'email_already_set') return { ok: false, error: 'This account already has a confirmed email.' }
      return { ok: false, error: 'Make an account first.' }
    case 429: return { ok: false, error: 'Too many emails. Try again later.' }
    case 502: return { ok: false, error: "We couldn't send the email. Try again in a little while." }
    default: return { ok: false, error: GENERIC_ERROR }
  }
}

// Brings the stored account's "needs an email" state up to date with the server (GET /me), because a link opened in
// another tab or browser changes it behind this tab's back. Best effort, and writes only when something changed.
export async function refreshAccount(serverUrl: string, fetchImpl: typeof fetch = fetch): Promise<void> {
  const session = readSession()
  if (!session) return
  try {
    const response = await fetchImpl(`${serverUrl}/me`, { headers: apiHeaders(session.accessToken) })
    if (!response.ok) return
    const data = await readJson(response)
    if (data.userId !== session.user.userId) return
    const needsEmail = data.needsEmail === true
    const email = typeof data.email === 'string' ? data.email : undefined
    if ((session.user.needsEmail === true) === needsEmail && session.user.email === email) return
    const user = { ...session.user, needsEmail: needsEmail || undefined, email }
    writeSession({ ...session, user })
  } catch { /* best effort */ }
}
