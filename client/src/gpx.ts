export function parseGpxCoordinates(xml: string): [number, number][] {
  const check = new DOMParser().parseFromString(xml, 'application/xml')
  if (check.querySelector('parsererror')) throw new Error('Invalid GPX file — could not parse XML.')

  const trkptRe = /<(?:[^:>\s]+:)?trkpt\b([^>]*)>/g
  const latRe = /lat="([^"]+)"/
  const lonRe = /lon="([^"]+)"/

  const coordinates: [number, number][] = []
  let m: RegExpExecArray | null

  while ((m = trkptRe.exec(xml)) !== null) {
    const attrs = m[1]
    const lat = parseFloat(latRe.exec(attrs)?.[1] ?? '')
    const lon = parseFloat(lonRe.exec(attrs)?.[1] ?? '')
    if (Number.isFinite(lat) && Number.isFinite(lon)) coordinates.push([lon, lat])
  }

  return coordinates
}

export type WaypointKind = 'aid' | 'food' | 'water' | 'other'

/** A `<wpt>` in a GPX file: somewhere on the route the organiser marked. */
export interface GpxWaypoint {
  coordinate: [number, number]
  kind: WaypointKind
  name: string | null
  description: string | null
}

/** The most waypoints drawn for one route. */
export const MAX_WAYPOINTS = 200

// In order: the first kind that matches wins, so "Aid station (water and food)" is an aid station.
// Keep in step with GpxRoute.kt and GpxRouteParser.swift; tests/gpx/kinds.json checks it.
const WAYPOINT_KINDS: { kind: WaypointKind; symbols: string[]; words: string[] }[] = [
  { kind: 'aid', symbols: ['aidstation', 'aid', 'firstaid', 'medicalfacility'], words: ['aid'] },
  {
    kind: 'food',
    symbols: ['food', 'foodsource', 'restaurant', 'fastfood', 'snack', 'energygel'],
    words: ['food', 'feed'],
  },
  { kind: 'water', symbols: ['water', 'watersource', 'drinkingwater', 'sportsdrink'], words: ['water'] },
]

/** The kind from the symbol or type name, or failing that from a word in the waypoint's name. */
export function waypointKind(sym: string | null, type: string | null, name: string | null): WaypointKind {
  const symbols = [sym, type].map(text => (text ?? '').toLowerCase().replace(/[^\p{L}\p{N}]/gu, ''))
  const words = (name ?? '').toLowerCase().split(/[^\p{L}]+/u)
  return (
    WAYPOINT_KINDS.find(k => k.symbols.some(s => symbols.includes(s))) ??
    WAYPOINT_KINDS.find(k => k.words.some(w => words.includes(w)))
  )?.kind ?? 'other'
}

/**
 * The waypoints in a GPX file, in file order. Over MAX_WAYPOINTS, aid, food and water are kept first.
 * Doesn't check that the file is valid XML: parseGpxCoordinates does, so call that first.
 */
export function parseGpxWaypoints(xml: string): GpxWaypoint[] {
  // Comment | CDATA | processing instruction | tag | text
  const tokenRe =
    /<!--[\s\S]*?-->|<!\[CDATA\[([\s\S]*?)\]\]>|<\?[\s\S]*?\?>|<(\/?)([^\s/>!?]+)((?:[^>"']|"[^"]*"|'[^']*')*)>|([^<]+)/g

  const waypoints: GpxWaypoint[] = []
  let attrs = ''
  let fields: Record<string, string> = {}
  let field: string | null = null // the child of <wpt> being read
  let depth = 0 // 0 outside a waypoint, 1 in <wpt>, 2 in one of its children

  for (const [, cdata, slash, tag, tagAttrs, text] of xml.replace(/\r\n?/g, '\n').matchAll(tokenRe)) {
    if (tag === undefined) {
      if (field) fields[field] += cdata ?? decodeEntities(text ?? '')
      continue
    }

    const name = tag.slice(tag.indexOf(':') + 1)
    if (!slash) {
      if (depth === 0) {
        if (name !== 'wpt') continue
        attrs = tagAttrs
        fields = {}
      } else if (depth === 1 && ['name', 'desc', 'sym', 'type'].includes(name)) {
        field = name
        fields[name] = ''
      }
      depth += 1
    }
    if ((slash || tagAttrs.endsWith('/')) && depth > 0) {
      depth -= 1
      if (depth === 1) field = null
      if (depth === 0) {
        const waypoint = toWaypoint(attrs, fields)
        if (waypoint) waypoints.push(waypoint)
      }
    }
  }

  if (waypoints.length <= MAX_WAYPOINTS) return waypoints
  return [...waypoints.filter(w => w.kind !== 'other'), ...waypoints.filter(w => w.kind === 'other')].slice(
    0,
    MAX_WAYPOINTS,
  )
}

function toWaypoint(attrs: string, fields: Record<string, string>): GpxWaypoint | null {
  const lat = numberAttribute(attrs, 'lat')
  const lon = numberAttribute(attrs, 'lon')
  // Out of range counts as unreadable: MapLibre throws on a latitude past the poles.
  if (!(Math.abs(lat) <= 90 && Math.abs(lon) <= 180)) return null
  // gpx.studio leaves stray waypoints at exactly 0, 0.
  if (lat === 0 && lon === 0) return null

  const text = (field: string) => fields[field]?.trim() || null
  const name = text('name')
  return {
    coordinate: [lon, lat],
    kind: waypointKind(text('sym'), text('type'), name),
    name,
    description: text('desc'),
  }
}

function numberAttribute(attrs: string, name: string): number {
  const match = new RegExp(`(?:^|\\s)${name}\\s*=\\s*(?:"([^"]*)"|'([^']*)')`).exec(attrs)
  const value = (match?.[1] ?? match?.[2] ?? '').trim()
  return value === '' ? NaN : Number(value)
}

const ENTITIES: Record<string, string> = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'" }

function decodeEntities(text: string): string {
  return text.replace(/&(?:#x([0-9a-f]+)|#(\d+)|(amp|lt|gt|quot|apos));/gi, (whole, hex, decimal, named) => {
    if (named) return ENTITIES[named] ?? whole
    const code = hex ? parseInt(hex, 16) : parseInt(decimal, 10)
    return code <= 0x10ffff ? String.fromCodePoint(code) : whole
  })
}
