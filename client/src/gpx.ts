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

// In order, for when a waypoint's symbol and type disagree: the first kind that matches wins.
// Keep in step with GpxRoute.kt and GpxRouteParser.swift; tests/gpx/kinds.json checks it.
const WAYPOINT_KINDS: { kind: WaypointKind; symbols: string[] }[] = [
  { kind: 'aid', symbols: ['aidstation', 'aid', 'firstaid', 'medicalfacility'] },
  { kind: 'food', symbols: ['food', 'foodsource', 'restaurant', 'fastfood', 'snack', 'energygel'] },
  { kind: 'water', symbols: ['water', 'watersource', 'drinkingwater', 'sportsdrink'] },
]

/** The kind, from the symbol or type name only: what a waypoint is called never changes its icon. */
export function waypointKind(sym: string | null, type: string | null): WaypointKind {
  const symbols = [sym, type].map(text => (text ?? '').toLowerCase().replace(/[^\p{L}\p{N}]/gu, ''))
  return WAYPOINT_KINDS.find(k => k.symbols.some(s => symbols.includes(s)))?.kind ?? 'other'
}

/**
 * The waypoints in a GPX file, in file order. Over MAX_WAYPOINTS, aid, food and water are kept first.
 * Doesn't check that the file is valid XML: parseGpxCoordinates does, so call that first.
 */
export function parseGpxWaypoints(xml: string): GpxWaypoint[] {
  const waypoints = scanWaypoints(xml).found.flatMap(f => f.waypoint ?? [])
  if (waypoints.length <= MAX_WAYPOINTS) return waypoints
  return [...waypoints.filter(w => w.kind !== 'other'), ...waypoints.filter(w => w.kind === 'other')].slice(
    0,
    MAX_WAYPOINTS,
  )
}

/** The symbol written for each kind, one that `waypointKind` and other GPX apps read back as it. */
const KIND_SYMBOLS: Record<WaypointKind, string> = {
  aid: 'Aid Station', food: 'Food', water: 'Drinking Water', other: 'Information',
}

/** The file with a waypoint added after its others, or before the route if it has none. The rest is left as it was. */
export function addGpxWaypoint(xml: string, waypoint: GpxWaypoint): string {
  const { found, route } = scanWaypoints(xml)
  if (!route) throw new Error('That file has no route in it.')
  const element = (tag: string, text: string | null) =>
    text ? `<${route.prefix}${tag}>${encodeText(text)}</${route.prefix}${tag}>` : ''
  const [lon, lat] = waypoint.coordinate
  // The order the GPX format asks for.
  const added = `<${route.prefix}wpt lat="${lat.toFixed(6)}" lon="${lon.toFixed(6)}">`
    + element('name', waypoint.name) + element('desc', waypoint.description) + element('sym', KIND_SYMBOLS[waypoint.kind])
    + `</${route.prefix}wpt>`
  const last = found[found.length - 1]
  return last ? `${xml.slice(0, last.end)}\n${added}${xml.slice(last.end)}` : `${xml.slice(0, route.start)}${added}\n${xml.slice(route.start)}`
}

/** The file without a waypoint, or null when it isn't in there (someone else changed the file). */
export function removeGpxWaypoint(xml: string, waypoint: GpxWaypoint): string | null {
  const match = scanWaypoints(xml).found.find(({ waypoint: w }) =>
    w && w.kind === waypoint.kind && w.name === waypoint.name && w.description === waypoint.description
    && w.coordinate[0] === waypoint.coordinate[0] && w.coordinate[1] === waypoint.coordinate[1])
  return match ? xml.slice(0, match.start).replace(/\r?\n[ \t]*$/, '') + xml.slice(match.end) : null
}

interface WaypointScan {
  /** Every `<wpt>` and where it is in the file; `waypoint` is null for one that can't be drawn. */
  found: { waypoint: GpxWaypoint | null; start: number; end: number }[]
  /** Where the first track or route starts, and the namespace prefix its tag has (`gpx:`, or nothing). */
  route: { start: number; prefix: string } | null
}

function scanWaypoints(xml: string): WaypointScan {
  // Comment | CDATA | processing instruction | tag | text
  const tokenRe =
    /<!--[\s\S]*?-->|<!\[CDATA\[([\s\S]*?)\]\]>|<\?[\s\S]*?\?>|<(\/?)([^\s/>!?]+)((?:[^>"']|"[^"]*"|'[^']*')*)>|([^<]+)/g

  const scan: WaypointScan = { found: [], route: null }
  let start = 0
  let attrs = ''
  let fields: Record<string, string> = {}
  let field: string | null = null // the child of <wpt> being read
  let depth = 0 // 0 outside a waypoint, 1 in <wpt>, 2 in one of its children

  for (const token of xml.matchAll(tokenRe)) {
    const [whole, cdata, slash, tag, tagAttrs, text] = token
    if (tag === undefined) {
      if (field) fields[field] += cdata === undefined ? decodeEntities(newlines(text ?? '')) : newlines(cdata)
      continue
    }

    const name = tag.slice(tag.indexOf(':') + 1)
    if (!slash) {
      if (depth === 0) {
        if (name === 'trk' || name === 'rte') {
          scan.route ??= { start: token.index, prefix: tag.slice(0, tag.length - name.length) }
        }
        if (name !== 'wpt') continue
        start = token.index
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
      if (depth === 0) scan.found.push({ waypoint: toWaypoint(attrs, fields), start, end: token.index + whole.length })
    }
  }
  return scan
}

/** Line endings as an XML parser reads them. */
function newlines(text: string): string {
  return text.replace(/\r\n?/g, '\n')
}

/** Text safe inside an element: escaped, without the control characters XML can't hold. */
function encodeText(text: string): string {
  return text
    .replace(/[\u0000-\u0008\u000b\u000c\u000e-\u001f\ufffe\uffff]/g, '')
    .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
}

function toWaypoint(attrs: string, fields: Record<string, string>): GpxWaypoint | null {
  const lat = numberAttribute(attrs, 'lat')
  const lon = numberAttribute(attrs, 'lon')
  // Out of range counts as unreadable: MapLibre throws on a latitude past the poles.
  if (!(Math.abs(lat) <= 90 && Math.abs(lon) <= 180)) return null
  // gpx.studio leaves stray waypoints at exactly 0, 0.
  if (lat === 0 && lon === 0) return null

  const text = (field: string) => fields[field]?.trim() || null
  return {
    coordinate: [lon, lat],
    kind: waypointKind(text('sym'), text('type')),
    name: text('name'),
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
