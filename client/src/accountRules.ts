// Small rules shared by the account forms and pages. No network and no React, so they can be unit-tested under plain node.

export const MIN_PASSWORD_LENGTH = 8

const EMAIL_PATTERN = /^[^@\s]+@[^@\s]+\.[^@\s]+$/

export function isEmailAddress(value: string): boolean {
  return EMAIL_PATTERN.test(value.trim())
}

// What's missing from a new password and its "type it again" box, or null when both are fine. Said above the Save
// button, so a greyed-out button always explains itself.
export function passwordProblem(password: string, again: string): string | null {
  if (password.length < MIN_PASSWORD_LENGTH) return `Use ${MIN_PASSWORD_LENGTH} or more characters`
  if (again !== password) return "The two passwords don't match"
  return null
}

// Where to go after a reset: only a page on this site (one leading /, no host), else the start page. The server has
// already checked it; this is the second lock.
export function safeReturnPath(value: string | null | undefined): string {
  if (!value || value[0] !== '/' || value[1] === '/' || value[1] === '\\') return '/'
  return /[\\\s\u0000-\u001f]/.test(value) ? '/' : value
}

// The page to come back to after "Forgot your password?": this one, unless it's one of the account link pages
// themselves (they'd only loop). Null means "just the start page".
export function currentPagePath(location: { pathname: string; search: string }): string | null {
  if (location.pathname.startsWith('/reset-password') || location.pathname.startsWith('/confirm-email')) return null
  const path = `${location.pathname}${location.search}`
  return safeReturnPath(path) === path ? path : null
}
