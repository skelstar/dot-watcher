import assert from 'node:assert/strict'
import test from 'node:test'
import { lastSeenWords, mapName, stateWords, type Entrant } from './entrants.ts'

const now = Date.parse('2026-12-16T09:00:00Z')
const base: Entrant = {
  userId: 'u1', raceNumber: '214', name: null, displayName: '214', joinedAt: '2026-12-16T07:00:00Z',
  state: 'not_started', notSeen: false, lastSeenAt: null, latitude: null, longitude: null,
}

test('an entrant who has not started yet', () => {
  assert.equal(stateWords(base, now), 'Not started')
})

test('sharing says when they were last heard from', () => {
  assert.equal(stateWords({ ...base, state: 'sharing', lastSeenAt: '2026-12-16T08:59:50Z' }, now), 'Sharing · 10 s ago')
})

test('not seen says for how long, never "missing"', () => {
  const words = stateWords({ ...base, state: 'sharing', notSeen: true, lastSeenAt: '2026-12-16T08:42:00Z' }, now)
  assert.equal(words, 'Not seen · 18 min')
  assert.ok(!/missing/i.test(words))
})

test('stopped, an hour or more ago', () => {
  assert.equal(stateWords({ ...base, state: 'stopped', lastSeenAt: '2026-12-16T07:30:00Z' }, now), 'Stopped · 1 h 30 min ago')
})

test('last seen is just the time since the last position', () => {
  assert.equal(lastSeenWords({ ...base, state: 'sharing', lastSeenAt: '2026-12-16T08:59:50Z' }, now), '10 s')
  assert.equal(lastSeenWords({ ...base, state: 'sharing', notSeen: true, lastSeenAt: '2026-12-16T08:42:00Z' }, now), '18 min')
  assert.equal(lastSeenWords({ ...base, state: 'stopped', lastSeenAt: '2026-12-16T07:56:00Z' }, now), '1 h 4 min')
})

test('last seen is empty when there has been no position', () => {
  assert.equal(lastSeenWords(base, now), '')
})

test('the map shows the short name, else the first word of the name', () => {
  assert.equal(mapName('Ana Lee', 'Annie'), 'Annie')
  assert.equal(mapName('Ana Lee', null), 'Ana')
  assert.equal(mapName('  Ana   Lee ', '  '), 'Ana')
  assert.equal(mapName('Pi', undefined), 'Pi')
  assert.equal(mapName(null, null), null)
})
