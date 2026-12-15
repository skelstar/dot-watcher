import assert from 'node:assert/strict'
import test from 'node:test'
import { ALONE, TAG_HEIGHT, followedRunnerIsOnMap, isGrouped, tagGroups, tagOffsets } from './raceTags.ts'

test('runners far apart each keep their tag beside their dot', () => {
  const offsets = tagOffsets(new Map([['214', { x: 0, y: 0 }], ['87', { x: 200, y: 0 }]]))
  assert.deepEqual(offsets.get('214'), ALONE)
  assert.deepEqual(offsets.get('87'), ALONE)
  assert.equal(isGrouped(ALONE), false)
})

test('close runners group, and anyone close to one of them joins', () => {
  const groups = tagGroups(new Map([
    ['a', { x: 0, y: 0 }], ['b', { x: 30, y: 0 }], ['c', { x: 60, y: 0 }], ['far', { x: 300, y: 0 }],
  ])).map(g => [...g].sort()).sort((a, b) => a.length - b.length)
  assert.deepEqual(groups, [['far'], ['a', 'b', 'c']])
})

test("grouped tags sit flush, in the dots' left-to-right order, up and to the right", () => {
  const dots = new Map([['left', { x: 0, y: 0 }], ['right', { x: 20, y: 0 }]])
  const offsets = tagOffsets(dots)
  const tip = (id: string) => ({ x: dots.get(id)!.x + offsets.get(id)!.x, y: dots.get(id)!.y + offsets.get(id)!.y })
  const left = tip('left')
  const right = tip('right')
  assert.ok(Math.abs(Math.hypot(right.x - left.x, right.y - left.y) - TAG_HEIGHT) < 0.01)
  assert.ok(left.x < right.x)
  assert.ok(left.y < 0 && right.y < 0)
  assert.ok(isGrouped(offsets.get('left')!))
})

test("a shared link's runner is on the map by race number or name, ignoring case", () => {
  const positions = [[{ runnerName: 'x1', raceNumber: 'NZL32' }], [{ runnerName: 'Mia', raceNumber: null }]]
  assert.equal(followedRunnerIsOnMap('nzl32', positions), true)
  assert.equal(followedRunnerIsOnMap(' mia ', positions), true)
  assert.equal(followedRunnerIsOnMap('214', positions), false)
  assert.equal(followedRunnerIsOnMap(null, positions), false)
  assert.equal(followedRunnerIsOnMap('214', undefined), false)
})
