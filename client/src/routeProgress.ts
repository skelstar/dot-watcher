// How far along a GPX route someone is, for ordering the group admin list. It is the distance along the route to
// the point on it nearest them, so it is a guide, not a measurement: a route that doubles back or passes near
// itself can place someone on the wrong leg, and GPS error moves the nearest point.

/** A distance along the route as kilometres, "12.4 km" (one decimal place). */
export function kilometres(metres: number): string {
  return `${(metres / 1000).toFixed(1)} km`
}

/** Metres per degree of latitude; longitude is scaled by cos(latitude) on top of this. */
const METRES_PER_DEGREE = 111_320

export interface RouteIndex {
  /** The route as [longitude, latitude] pairs. */
  points: [number, number][]
  /** Metres along the route at each point; cumulative[0] is 0. */
  cumulative: number[]
}

function metresBetween(a: [number, number], b: [number, number]): number {
  const mid = ((a[1] + b[1]) / 2) * (Math.PI / 180)
  return Math.hypot((b[0] - a[0]) * Math.cos(mid) * METRES_PER_DEGREE, (b[1] - a[1]) * METRES_PER_DEGREE)
}

/** Measure the route once, so each runner's position is then a single pass over it. */
export function indexRoute(points: [number, number][]): RouteIndex {
  const cumulative = [0]
  for (let i = 1; i < points.length; i++) cumulative.push(cumulative[i - 1] + metresBetween(points[i - 1], points[i]))
  return { points, cumulative }
}

/**
 * Metres along the route to the point on it nearest (longitude, latitude); null when the route has fewer than two
 * points.
 */
export function progressAlongRoute(route: RouteIndex, longitude: number, latitude: number): number | null {
  const { points, cumulative } = route
  if (points.length < 2) return null

  const cosLat = Math.cos(latitude * (Math.PI / 180))
  let bestDistance = Infinity
  let bestProgress = 0
  for (let i = 0; i < points.length - 1; i++) {
    // Work in metres east and north of the segment's start.
    const ax = 0
    const ay = 0
    const bx = (points[i + 1][0] - points[i][0]) * cosLat * METRES_PER_DEGREE
    const by = (points[i + 1][1] - points[i][1]) * METRES_PER_DEGREE
    const px = (longitude - points[i][0]) * cosLat * METRES_PER_DEGREE
    const py = (latitude - points[i][1]) * METRES_PER_DEGREE
    const lengthSquared = (bx - ax) ** 2 + (by - ay) ** 2
    const t = lengthSquared === 0 ? 0 : Math.max(0, Math.min(1, (px * bx + py * by) / lengthSquared))
    const distance = Math.hypot(px - t * bx, py - t * by)
    if (distance < bestDistance) {
      bestDistance = distance
      bestProgress = cumulative[i] + t * (cumulative[i + 1] - cumulative[i])
    }
  }
  return bestProgress
}
