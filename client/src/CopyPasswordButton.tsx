import { useEffect, useRef, useState } from 'react'
import { copyText } from './clipboard.ts'
import { linkButton } from './accountFormStyles.ts'

const FEEDBACK_MS = 2000

// "Copy" beside a new password: a password manager may have filled in a long one, and the person will want it somewhere
// else too (a note, another device). Says "Copied" for a moment so they know it worked.
export default function CopyPasswordButton({ value }: { value: string }) {
  const [state, setState] = useState<'idle' | 'copied' | 'failed'>('idle')
  const timer = useRef<number | undefined>(undefined)

  useEffect(() => () => window.clearTimeout(timer.current), [])

  async function handleCopy() {
    const ok = await copyText(value)
    setState(ok ? 'copied' : 'failed')
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(() => setState('idle'), FEEDBACK_MS)
  }

  return (
    <button
      type="button"
      style={{ ...linkButton, padding: 0, ...(value === '' ? { opacity: 0.4, cursor: 'not-allowed' } : {}) }}
      disabled={value === ''}
      onClick={() => { void handleCopy() }}
      aria-live="polite"
    >
      {state === 'copied' ? 'Copied' : state === 'failed' ? "Couldn't copy" : 'Copy'}
    </button>
  )
}
