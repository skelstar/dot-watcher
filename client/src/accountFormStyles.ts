import type { CSSProperties } from 'react'

// The look of the small account forms: the sign-in panel, "forgot your password", "add your email" and the reset page.

export const heading: CSSProperties = {
  fontSize: '1.15rem',
  fontWeight: 700,
  textAlign: 'center',
  margin: 0,
}

export const bodyText: CSSProperties = {
  margin: 0,
  fontSize: '0.9rem',
  color: '#57606a',
  textAlign: 'center',
}

export const muted: CSSProperties = {
  color: '#8b949e',
}

export const fieldLabel: CSSProperties = {
  fontSize: '0.8rem',
  fontWeight: 600,
  color: '#57606a',
}

export const input: CSSProperties = {
  fontSize: '1rem',
  padding: '0.6rem',
  borderRadius: 6,
  border: '1px solid #d0d7de',
  outline: 'none',
}

export const hint: CSSProperties = {
  fontSize: '0.75rem',
  color: '#8b949e',
}

export const errorText: CSSProperties = {
  margin: 0,
  fontSize: '0.85rem',
  color: '#dc2626',
}

export const primaryButton: CSSProperties = {
  fontSize: '1rem',
  padding: '0.65rem',
  marginTop: '0.25rem',
  borderRadius: 6,
  border: 'none',
  background: '#1f6feb',
  color: '#fff',
  cursor: 'pointer',
  fontWeight: 600,
}

// Inline styles can't use :disabled, so the form picks this when the submit button is not usable.
export const primaryButtonDisabled: CSSProperties = {
  background: '#d0d7de',
  color: '#8b949e',
  cursor: 'not-allowed',
}

export const secondaryButton: CSSProperties = {
  ...primaryButton,
  background: '#eaeef2',
  color: '#24292f',
}

export const linkButton: CSSProperties = {
  fontSize: '0.85rem',
  padding: '0.25rem',
  border: 'none',
  background: 'none',
  color: '#57606a',
  cursor: 'pointer',
  textDecoration: 'underline',
}
