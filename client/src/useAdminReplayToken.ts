import { useEffect, useState } from 'react'
import { apiHeaders } from './apiHeaders.ts'
import { readAdminToken } from './adminToken.ts'

/**
 * The admin token from this tab, once the server has accepted it for this session's recording; null
 * otherwise. Replay is shown only with it. A token that has gone stale leaves the ordinary live view.
 */
export function useAdminReplayToken(serverUrl: string, inviteCode: string | null): string | null {
  const [accepted, setAccepted] = useState<string | null>(null)

  useEffect(() => {
    setAccepted(null)
    const token = readAdminToken()
    if (!inviteCode || !token) return

    let cancelled = false
    fetch(`${serverUrl}/session-invites/${inviteCode}/recording/meta`, { headers: apiHeaders(token, 'web-admin') })
      // 404 is "no recording yet": the token itself was fine.
      .then(res => { if (!cancelled && (res.ok || res.status === 404)) setAccepted(token) })
      .catch(() => undefined)
    return () => { cancelled = true }
  }, [serverUrl, inviteCode])

  return accepted
}
