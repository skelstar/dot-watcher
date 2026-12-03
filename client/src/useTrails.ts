import { useEffect, useMemo, useState } from 'react'
import type { RunnerPosition } from './types.ts'
import { apiHeaders } from './apiHeaders.ts'
import { usePageVisible } from './usePageVisible.ts'
import { parseNdjson } from './useSessionTimelineLogic.ts'

const REFRESH_MS = 15_000

/**
 * The last 30 minutes of each runner the watcher has turned a trail on for. The server sets the limit, so
 * older positions never reach the page. Null positions when no trail is on, and then nothing is fetched.
 */
export function useTrails(serverUrl: string, inviteCode: string | null, enabled: boolean) {
  const pageVisible = usePageVisible()
  const [runners, setRunners] = useState<Set<string>>(new Set())
  const [recent, setRecent] = useState<RunnerPosition[]>([])
  const anyOn = enabled && runners.size > 0

  useEffect(() => {
    setRunners(new Set())
    setRecent([])
  }, [serverUrl, inviteCode])

  useEffect(() => {
    if (!inviteCode || !anyOn || !pageVisible) return
    let cancelled = false

    async function load() {
      try {
        const res = await fetch(`${serverUrl}/session-invites/${inviteCode}/trail`, { headers: apiHeaders() })
        if (cancelled || !res.ok) return
        const positions = parseNdjson(await res.text())
        if (!cancelled) setRecent(positions)
      } catch {
        // Keep the trail already drawn; the next refresh tries again.
      }
    }

    void load()
    const id = setInterval(() => void load(), REFRESH_MS)
    return () => { cancelled = true; clearInterval(id) }
  }, [serverUrl, inviteCode, anyOn, pageVisible])

  const positions = useMemo(
    () => anyOn ? recent.filter(p => runners.has(p.runnerName)) : null,
    [anyOn, recent, runners],
  )

  function toggle(name: string) {
    setRunners(prev => {
      const next = new Set(prev)
      if (!next.delete(name)) next.add(name)
      return next
    })
  }

  return { runners, positions, toggle }
}
