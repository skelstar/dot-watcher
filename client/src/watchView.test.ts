import assert from 'node:assert/strict'
import test from 'node:test'
import { clockText, lastSeenText, nextUpdateFraction, statusLine, watchState, type WatchViewDto } from './watchView.ts'

const NOW = Date.parse('2026-10-25T09:00:00Z')

function view(overrides: Partial<WatchViewDto> = {}): WatchViewDto {
  return {
    label: 'AL',
    ended: false,
    live: true,
    position: {
      latitude: -41.17,
      longitude: 174.77,
      heading: 90,
      timestamp: '2026-10-25T08:59:55Z',
      receivedAt: '2026-10-25T08:59:55Z',
    },
    ...overrides,
  }
}

test('an ended run is ended, whatever else the server says', () => {
  assert.deepEqual(watchState(view({ ended: true, position: null, live: false }), NOW), { kind: 'ended' })
})

test('a run with no position yet is waiting', () => {
  assert.deepEqual(watchState(view({ position: null, live: false }), NOW), { kind: 'waiting' })
})

test('a live runner is live', () => {
  assert.deepEqual(watchState(view(), NOW), { kind: 'live' })
})

test('a runner the server has stopped hearing from is stale, measured from when the server last heard', () => {
  const stale = view({
    live: false,
    position: {
      latitude: -41.17,
      longitude: 174.77,
      heading: null,
      timestamp: '2026-10-25T08:00:00Z', // the phone's clock is wrong; it is ignored
      receivedAt: '2026-10-25T08:47:00Z',
    },
  })
  assert.deepEqual(watchState(stale, NOW), { kind: 'stale', lastSeenMs: 13 * 60 * 1000 })
})

const trip = { expiresAt: '2026-10-31T09:00:00Z', runStartedAt: '2026-10-25T07:00:00Z', lastHeardAt: null }

test('a trip link while the person is out is like any other link', () => {
  assert.deepEqual(watchState(view({ trip }), NOW), { kind: 'live' })
  assert.deepEqual(watchState(view({ trip, position: null, live: false }), NOW), { kind: 'waiting' })
})

test('a trip link between runs says they are not out', () => {
  const state = watchState(view({ position: null, live: false, trip: { ...trip, runStartedAt: null } }), NOW)
  assert.deepEqual(state, { kind: 'notOut', lastHeardAt: null, expiresAt: trip.expiresAt })
  assert.equal(statusLine(state, NOW, null), 'Not out right now')
})

test('a trip link whose last run went silent says when they were last heard from', () => {
  const lastHeardAt = '2026-10-25T07:00:00Z'
  const state = watchState(view({ position: null, live: false, trip: { ...trip, runStartedAt: null, lastHeardAt } }), NOW)
  assert.equal(statusLine(state, NOW, null), 'Not out right now · last heard from 2 hr ago')
})

test('a time is on its own today, and has its date on any other day', () => {
  const at = (iso: string) => clockText(iso, NOW, 'en-GB', 'UTC')
  assert.match(at('2026-10-25T07:05:00Z'), /^0?7:05$/)
  assert.match(at('2026-10-31T07:05:00Z'), /Sat.*31 Oct.*7:05/)
})

test('the countdown to the next position runs from 1 to 0 and stays there', () => {
  const due = (nextUpdateInSeconds: number | null, overrides: Partial<WatchViewDto> = {}) =>
    view({ position: { ...view().position!, nextUpdateInSeconds, updateIntervalSeconds: 300 }, ...overrides })
  assert.equal(nextUpdateFraction(due(300), NOW, NOW), 1)
  assert.equal(nextUpdateFraction(due(180), NOW, NOW + 30_000), 0.5)
  assert.equal(nextUpdateFraction(due(5), NOW, NOW + 60_000), 0)
  assert.equal(nextUpdateFraction(due(300), NOW, NOW - 500), 1) // the once-a-second clock can be behind the answer
})

test('there is no countdown when no next position is known or expected', () => {
  const position = { ...view().position!, nextUpdateInSeconds: 10, updateIntervalSeconds: 15 }
  assert.equal(nextUpdateFraction(view(), NOW, NOW), null) // an older server
  assert.equal(nextUpdateFraction(view({ position: { ...position, nextUpdateInSeconds: null } }), NOW, NOW), null)
  assert.equal(nextUpdateFraction(view({ position, live: false }), NOW, NOW), null)
  assert.equal(nextUpdateFraction(view({ position, ended: true }), NOW, NOW), null)
  assert.equal(nextUpdateFraction(view({ position: null }), NOW, NOW), null)
})

test('last seen reads naturally at each scale', () => {
  assert.equal(lastSeenText(0), 'just now')
  assert.equal(lastSeenText(9_000), 'just now')
  assert.equal(lastSeenText(42_000), '42 s ago')
  assert.equal(lastSeenText(3 * 60_000), '3 min ago')
  assert.equal(lastSeenText(60 * 60_000), '1 hr ago')
  assert.equal(lastSeenText((2 * 60 + 5) * 60_000), '2 hr 5 min ago')
  assert.equal(lastSeenText(-5_000), 'just now')
})

test('the status line says what is happening', () => {
  assert.equal(statusLine({ kind: 'ended' }, NOW, null), 'This run has ended')
  assert.equal(statusLine({ kind: 'waiting' }, NOW, null), 'Waiting for the first position…')
  assert.equal(statusLine({ kind: 'live' }, NOW, '2026-10-25T08:59:30Z'), 'Live · updated 30 s ago')
  assert.equal(
    statusLine({ kind: 'stale', lastSeenMs: 13 * 60_000 }, NOW, '2026-10-25T08:47:00Z'),
    'Not updating · last seen 13 min ago',
  )
})

test('while the ring counts down the line is just Live, until a position is late', () => {
  const line = (ageSeconds: number, interval: number | null) =>
    statusLine({ kind: 'live' }, NOW, new Date(NOW - ageSeconds * 1000).toISOString(), interval)
  assert.equal(line(180, 300), 'Live')
  assert.equal(line(310, 300), 'Live') // due, but the page may not have asked yet
  assert.equal(line(360, 300), 'Live · updated 6 min ago')
  assert.equal(line(25, 15), 'Live')
  assert.equal(line(42, 15), 'Live · updated 42 s ago')
  assert.equal(line(12, null), 'Live · updated 12 s ago') // no ring
})
