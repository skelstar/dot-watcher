// Race-number tags on the web watch page (.ai/plans/scan-and-run.md, "Race numbers on the map"): a runner in a group
// shown by number is a small dot on their position with their whole number on a tag running up and to the right at
// 45°. When runners are close on screen their tags group together: flush along their long edges, in the same
// left-to-right order as the dots, a little up and to the right, each joined to its dot by a thin line. The same
// layout as the phones (iOS RaceTagLayout, Android RaceTags.kt).

export interface ScreenPoint {
  x: number
  y: number
}

/** Dots closer than this on screen, in px, share a group (and anyone close to one of them). */
export const GROUP_DISTANCE = 40
/** The tag's height: also how far apart grouped tags sit, so their long edges touch. */
export const TAG_HEIGHT = 17
/** The small dot's radius, and the gap between it and a tag on its own. */
export const DOT_RADIUS = 7
export const GAP = 3
/** How far a group sits from the middle of its dots, up and to the right. */
export const LIFT = 34

const HALF_ROOT_2 = Math.SQRT1_2
/** Along a tag (up and to the right). */
export const ALONG: ScreenPoint = { x: HALF_ROOT_2, y: -HALF_ROOT_2 }
/** Across tags (down and to the right, so later tags sit further right). */
export const ACROSS: ScreenPoint = { x: HALF_ROOT_2, y: HALF_ROOT_2 }
/** A tag on its own: its point just beside the dot. */
export const ALONE: ScreenPoint = { x: ALONG.x * (DOT_RADIUS + GAP), y: ALONG.y * (DOT_RADIUS + GAP) }

/** The ids in groups: any two dots within GROUP_DISTANCE are in the same one. */
export function tagGroups(points: Map<string, ScreenPoint>): string[][] {
  const ids = [...points.keys()].sort()
  const parent = new Map(ids.map(id => [id, id]))
  const root = (id: string): string => {
    let current = id
    while (parent.get(current) !== current) current = parent.get(current)!
    return current
  }
  for (let i = 0; i < ids.length; i++) {
    for (let j = i + 1; j < ids.length; j++) {
      const p = points.get(ids[i])!
      const q = points.get(ids[j])!
      if (Math.hypot(p.x - q.x, p.y - q.y) < GROUP_DISTANCE) parent.set(root(ids[i]), root(ids[j]))
    }
  }
  const groups = new Map<string, string[]>()
  for (const id of ids) {
    const r = root(id)
    groups.set(r, [...(groups.get(r) ?? []), id])
  }
  return [...groups.values()]
}

/** From each dot to where its tag's point goes, for dots at `points` (px, any origin), by id. */
export function tagOffsets(points: Map<string, ScreenPoint>): Map<string, ScreenPoint> {
  const result = new Map<string, ScreenPoint>()
  for (const group of tagGroups(points)) {
    if (group.length === 1) {
      result.set(group[0], ALONE)
      continue
    }
    // Left to right as the dots are; top to bottom where two are level.
    const ordered = [...group].sort((a, b) => {
      const p = points.get(a)!
      const q = points.get(b)!
      return p.x !== q.x ? p.x - q.x : p.y - q.y
    })
    const centre = {
      x: group.reduce((sum, id) => sum + points.get(id)!.x, 0) / group.length,
      y: group.reduce((sum, id) => sum + points.get(id)!.y, 0) / group.length,
    }
    const base = { x: centre.x + ALONG.x * LIFT, y: centre.y + ALONG.y * LIFT }
    const middle = (group.length - 1) / 2
    ordered.forEach((id, index) => {
      const shift = (index - middle) * TAG_HEIGHT
      const dot = points.get(id)!
      result.set(id, { x: base.x + ACROSS.x * shift - dot.x, y: base.y + ACROSS.y * shift - dot.y })
    })
  }
  return result
}

/** Whether a tag has moved away from its dot into a group, so a line joins them. */
export function isGrouped(offset: ScreenPoint): boolean {
  return Math.hypot(offset.x, offset.y) > DOT_RADIUS + GAP + 1
}

/**
 * Whether the runner a shared race link follows (`?follow=214`, .ai/plans/scan-and-run.md) is on the map yet, by name
 * or race number, ignoring case. False when there's no one to follow, so callers check that first.
 */
export function followedRunnerIsOnMap(
  follow: string | null | undefined,
  positions: { runnerName: string; raceNumber?: string | null }[][] | undefined,
): boolean {
  const target = follow?.trim().toUpperCase()
  if (!target || !positions) return false
  return positions.some(track =>
    track.some(p => p.runnerName.toUpperCase() === target || p.raceNumber?.toUpperCase() === target))
}
