// The admin Bots tab's form (see .ai/plans/bot-dot-army.md): turns what's typed into the bot service's instruction.
// Kept apart from the component so it can be tested. The service checks everything again; this only catches typos early.

/** The group choice for a bot that joins none, and is seen as a person nearby. */
export const NO_GROUP = 'none'

export interface BotFormValues {
  inviteCode: string
  initials: string
  raceNumber: string
  name: string
  pace: string // "6:00" (minutes:seconds per km) or "6" (minutes)
  spreadPct: string
  startInMinutes: string // "" or "0" for now
  endStillSeconds: string
  gpx: string
}

/** "6:00" is 360 seconds per km; "5.5" is 330; null when it isn't a pace. */
export function parsePace(text: string): number | null {
  const t = text.trim()
  const colon = /^(\d{1,2}):([0-5]\d)$/.exec(t)
  if (colon) return Number(colon[1]) * 60 + Number(colon[2])
  const minutes = /^\d{1,2}(\.\d+)?$/.exec(t)
  return minutes ? Math.round(Number(t) * 60) : null
}

/** 360 -> "6:00". */
export function formatPace(secPerKm: number): string {
  const s = Math.round(secPerKm)
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`
}

/** The distance along points given as [lon, lat], in metres. */
export function routeLengthMeters(points: [number, number][]): number {
  const R = 6_371_000
  const rad = (d: number) => (d * Math.PI) / 180
  let total = 0
  for (let i = 1; i < points.length; i++) {
    const [lon1, lat1] = points[i - 1]
    const [lon2, lat2] = points[i]
    const a = Math.sin(rad(lat2 - lat1) / 2) ** 2
      + Math.cos(rad(lat1)) * Math.cos(rad(lat2)) * Math.sin(rad(lon2 - lon1) / 2) ** 2
    total += 2 * R * Math.asin(Math.min(1, Math.sqrt(a)))
  }
  return total
}

/**
 * The route's shape as an SVG path in a box 100 units on its longer side, north up, with its start point.
 * Points are [lon, lat]; longitude is narrowed by the latitude so the shape isn't stretched.
 */
export function routeShape(points: [number, number][]): { d: string; width: number; height: number; start: [number, number] } {
  const k = Math.cos((points[0][1] * Math.PI) / 180)
  const flat = points.map(([lon, lat]) => [lon * k, -lat])
  let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity
  for (const [x, y] of flat) {
    minX = Math.min(minX, x); maxX = Math.max(maxX, x)
    minY = Math.min(minY, y); maxY = Math.max(maxY, y)
  }
  const scale = 100 / (Math.max(maxX - minX, maxY - minY) || 1)
  const fitted = flat.map(([x, y]) => [(x - minX) * scale, (y - minY) * scale] as [number, number])
  return {
    d: fitted.map(([x, y], i) => `${i ? 'L' : 'M'}${x.toFixed(2)} ${y.toFixed(2)}`).join(''),
    width: (maxX - minX) * scale,
    height: (maxY - minY) * scale,
    start: fitted[0],
  }
}

export type BuiltInstruction = { ok: true; body: Record<string, unknown> } | { ok: false; error: string }

/** The instruction for POST /admin/bots, or what's wrong with the form. */
export function buildInstruction(values: BotFormValues, botId: string, now: Date): BuiltInstruction {
  if (!values.inviteCode) return { ok: false, error: 'Pick a group.' }
  const initials = values.initials.trim()
  const raceNumber = values.raceNumber.trim()
  const grouped = values.inviteCode !== NO_GROUP
  if (grouped && !initials && !raceNumber) return { ok: false, error: 'Give initials (1 or 2 letters) or a race number.' }
  if (initials && !/^[A-Za-z]{1,2}$/.test(initials)) return { ok: false, error: 'Initials are 1 or 2 letters.' }
  const pace = parsePace(values.pace)
  if (pace === null || pace < 120 || pace > 1800) return { ok: false, error: 'Pace is minutes per km, like 6:00 (between 2:00 and 30:00).' }
  const spread = values.spreadPct.trim() === '' ? 0 : Number(values.spreadPct)
  if (!Number.isFinite(spread) || spread < 0 || spread > 30) return { ok: false, error: 'Spread is a percentage from 0 to 30.' }
  const startIn = values.startInMinutes.trim() === '' ? 0 : Number(values.startInMinutes)
  if (!Number.isFinite(startIn) || startIn < 0 || startIn > 24 * 60) return { ok: false, error: 'Start is 0 to 1440 minutes from now.' }
  const still = values.endStillSeconds.trim() === '' ? 120 : Number(values.endStillSeconds)
  if (!Number.isFinite(still) || still < 0 || still > 3600) return { ok: false, error: 'Standing still is 0 to 3600 seconds.' }
  if (!values.gpx.trim()) return { ok: false, error: 'Choose a GPX file for the route.' }

  return {
    ok: true,
    body: {
      botId,
      type: 'route',
      ...(grouped ? {
        joinCode: values.inviteCode,
        ...(initials ? { initials: initials.toUpperCase() } : {}),
        ...(raceNumber ? { raceNumber } : {}),
        ...(values.name.trim() ? { name: values.name.trim() } : {}),
      } : {}),
      gpx: values.gpx,
      paceSecPerKm: pace,
      spreadPct: spread,
      startAt: new Date(now.getTime() + startIn * 60_000).toISOString(),
      endStillSeconds: still,
    },
  }
}
