import type { AuthUser, KeyValueStore } from './authStorage.ts'

// "Add your email" after sign-in (see .ai/plans/password-reset.md): asked once a day at most, so "Not now" isn't nagged.

export const EMAIL_PROMPT_INTERVAL_MS = 24 * 60 * 60 * 1000
export const EMAIL_PROMPT_KEY = 'dotwatcher-email-prompt-at'

function defaultStore(): KeyValueStore | null {
  try {
    return globalThis.localStorage ?? null
  } catch {
    return null
  }
}

export function shouldAskForEmail(user: AuthUser, lastAskedAt: number | null, now: number): boolean {
  if (user.needsEmail !== true) return false
  return lastAskedAt === null || now - lastAskedAt >= EMAIL_PROMPT_INTERVAL_MS
}

export function readLastAsked(store: KeyValueStore | null = defaultStore()): number | null {
  try {
    const raw = store?.getItem(EMAIL_PROMPT_KEY)
    const value = raw ? Number(raw) : NaN
    return Number.isFinite(value) ? value : null
  } catch {
    return null
  }
}

export function markAsked(now: number, store: KeyValueStore | null = defaultStore()): void {
  try { store?.setItem(EMAIL_PROMPT_KEY, String(now)) } catch { /* nothing to do */ }
}
