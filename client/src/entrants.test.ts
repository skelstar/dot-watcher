import assert from 'node:assert/strict'
import test from 'node:test'
import { stateWords, type Entrant } from './entrants.ts'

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
