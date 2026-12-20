import assert from 'node:assert/strict'
import test from 'node:test'
import {
  earliestActivityMs,
  findAdaptiveCountdowns,
  findGpsSignalLoss,
  findLastSeenMs,
  findRunnersWithGap,
  findSleepingRunners,
  findRunnersWithLowBattery,
  findUltraConstrainedRunners,
  formatCountdownSeconds,
  formatShortTimeOfDay,
  formatTimeOfDay,
  GRACE_MS,
  isRangeCovered,
  latestActivityMs,
  livePollingError,
  maxOrNull,
  mergeIntoByRunner,
  mergeRange,
  nextPositionAfterMs,
  previousPositionBeforeMs,
  normalizeUpdate,
  parseNdjson,
  positionsAtCutoff,
} from './useSessionTimelineLogic.ts'

const NORMAL_INTERVAL_MS = 15_000

test('mergeRange inserts a disjoint range in sorted order', () => {
  const ranges = mergeRange([{ since: 0, until: 10 }], { since: 20, until: 30 })
  assert.deepEqual(ranges, [{ since: 0, until: 10 }, { since: 20, until: 30 }])
})

test('mergeRange coalesces overlapping ranges', () => {
  const ranges = mergeRange([{ since: 0, until: 10 }], { since: 5, until: 15 })
  assert.deepEqual(ranges, [{ since: 0, until: 15 }])
})

test('mergeRange coalesces adjacent/touching ranges', () => {
  const ranges = mergeRange([{ since: 0, until: 10 }], { since: 10, until: 20 })
  assert.deepEqual(ranges, [{ since: 0, until: 20 }])
})

test('mergeRange can bridge two existing ranges into one', () => {
  const ranges = mergeRange([{ since: 0, until: 10 }, { since: 30, until: 40 }], { since: 10, until: 30 })
  assert.deepEqual(ranges, [{ since: 0, until: 40 }])
})

test('isRangeCovered is true only when a single range fully contains the query', () => {
  const ranges = [{ since: 0, until: 10 }, { since: 20, until: 30 }]
  assert.equal(isRangeCovered(ranges, 2, 8), true)
  assert.equal(isRangeCovered(ranges, 0, 10), true)
  assert.equal(isRangeCovered(ranges, 5, 25), false)
  assert.equal(isRangeCovered(ranges, 40, 50), false)
})

test('livePollingError names a missing invite and falls back to the status code', () => {
  assert.equal(livePollingError(404), 'Invite not found.')
  assert.equal(livePollingError(500), 'Live update failed: HTTP 500')
  assert.equal(livePollingError(403), 'This code is for joining the race. To watch, ask a runner for the watch link.')
})

test('parseNdjson parses camelCase lines', () => {
  const line = JSON.stringify({ runnerName: 'Alice', latitude: 1, longitude: 2, heading: 90, timestamp: 't1' })
  assert.deepEqual(parseNdjson(line), [{ runnerName: 'Alice', latitude: 1, longitude: 2, heading: 90, timestamp: 't1', nextExpectedAt: null, isUltraConstrained: false, batteryLevel: null }])
})

test('parseNdjson normalises legacy PascalCase lines', () => {
  const line = JSON.stringify({ RunnerName: 'Bob', Latitude: 1, Longitude: 2, Timestamp: 't1' })
  assert.deepEqual(parseNdjson(line), [{ runnerName: 'Bob', latitude: 1, longitude: 2, heading: null, timestamp: 't1', nextExpectedAt: null, isUltraConstrained: false, batteryLevel: null }])
})

test('mergeIntoByRunner appends and sorts by timestamp, de-duping exact repeats', () => {
  const initial = new Map([['Alice', [{ runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' }]]])
  const merged = mergeIntoByRunner(initial, [
    { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:00:10Z' },
    { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
  ])
  assert.equal(merged.get('Alice')?.length, 2)
  assert.equal(merged.get('Alice')?.[0].timestamp, '2024-01-01T00:00:00Z')
  assert.equal(merged.get('Alice')?.[1].timestamp, '2024-01-01T00:00:10Z')
})

test('latestActivityMs is null when no runner has reported in', () => {
  assert.equal(latestActivityMs(new Map()), null)
})

test('latestActivityMs is the max last-position timestamp across all runners', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:00:10Z' },
    ]],
    ['Bob', [
      { runnerName: 'Bob', latitude: 2, longitude: 2, heading: null, timestamp: '2024-01-01T00:00:20Z' },
    ]],
  ])
  assert.equal(latestActivityMs(byRunner), new Date('2024-01-01T00:00:20Z').getTime())
})

test('earliestActivityMs is null when no runner has reported in', () => {
  assert.equal(earliestActivityMs(new Map()), null)
})

test('earliestActivityMs is the min first-position timestamp across all runners', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:10Z' },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:00:20Z' },
    ]],
    ['Bob', [
      { runnerName: 'Bob', latitude: 2, longitude: 2, heading: null, timestamp: '2024-01-01T00:00:05Z' },
    ]],
  ])
  assert.equal(earliestActivityMs(byRunner), new Date('2024-01-01T00:00:05Z').getTime())
})

test('nextPositionAfterMs is null when nobody has a later position', () => {
  assert.equal(nextPositionAfterMs(new Map(), 0), null)
  const byRunner = new Map([
    ['Alice', [{ runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:10Z' }]],
  ])
  assert.equal(nextPositionAfterMs(byRunner, new Date('2024-01-01T00:00:10Z').getTime()), null)
})

test('nextPositionAfterMs is the earliest strictly-later timestamp across all runners', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:10Z' },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:20:00Z' },
    ]],
    ['Bob', [
      { runnerName: 'Bob', latitude: 2, longitude: 2, heading: null, timestamp: '2024-01-01T00:05:00Z' },
    ]],
  ])
  const after = (iso: string) => nextPositionAfterMs(byRunner, new Date(iso).getTime())
  assert.equal(after('2024-01-01T00:00:00Z'), new Date('2024-01-01T00:00:10Z').getTime())
  assert.equal(after('2024-01-01T00:00:10Z'), new Date('2024-01-01T00:05:00Z').getTime())
  // Past Bob's only position: skips the 15-minute gap straight to Alice's next one.
  assert.equal(after('2024-01-01T00:05:00Z'), new Date('2024-01-01T00:20:00Z').getTime())
})

test('maxOrNull returns the larger value when both are known', () => {
  assert.equal(maxOrNull(10, 20), 20)
  assert.equal(maxOrNull(20, 10), 20)
})

test('maxOrNull falls back to whichever side is known when the other is null', () => {
  assert.equal(maxOrNull(null, 20), 20)
  assert.equal(maxOrNull(10, null), 10)
  assert.equal(maxOrNull(null, null), null)
})

test('findGpsSignalLoss returns an empty set when every reading has a real heading', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: -41.28605, longitude: 174.7762, heading: 91, timestamp: '2024-01-01T00:00:15Z' },
    ]],
  ])
  assert.deepEqual(findGpsSignalLoss(byRunner), new Set())
})

test('findGpsSignalLoss flags a runner whose latest reading has a null heading', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: -41.28605, longitude: 174.7762, heading: null, timestamp: '2024-01-01T00:00:15Z' },
    ]],
  ])
  assert.deepEqual(findGpsSignalLoss(byRunner), new Set(['Alice']))
})

test('findGpsSignalLoss includes every currently-affected runner, not just one', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: -41.28605, longitude: 174.7762, heading: null, timestamp: '2024-01-01T00:00:15Z' },
    ]],
    ['Bob', [
      { runnerName: 'Bob', latitude: 0, longitude: 0, heading: 180, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Bob', latitude: 0.0001, longitude: 0, heading: null, timestamp: '2024-01-01T00:01:00Z' },
    ]],
    ['Carol', [
      { runnerName: 'Carol', latitude: 10, longitude: 10, heading: 45, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Carol', latitude: 10.0001, longitude: 10, heading: 46, timestamp: '2024-01-01T00:01:00Z' },
    ]],
  ])
  assert.deepEqual(findGpsSignalLoss(byRunner), new Set(['Alice', 'Bob']))
})

test('findGpsSignalLoss stays flagged until GPS_JUMP_CLEAR_STREAK readings with a real heading follow', () => {
  const base = { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762 }
  const positions = [
    { ...base, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
    // Heading lost here...
    { ...base, heading: null, timestamp: '2024-01-01T00:00:15Z' },
    // ...one reading with a real heading isn't enough to clear it...
    { ...base, heading: 91, timestamp: '2024-01-01T00:00:30Z' },
  ]
  assert.deepEqual(findGpsSignalLoss(new Map([['Alice', positions]])), new Set(['Alice']))

  // ...nor two...
  const twoGood = [...positions, { ...base, heading: 92, timestamp: '2024-01-01T00:00:45Z' }]
  assert.deepEqual(findGpsSignalLoss(new Map([['Alice', twoGood]])), new Set(['Alice']))

  // ...but a third consecutive reading with a real heading clears it.
  const threeGood = [...twoGood, { ...base, heading: 93, timestamp: '2024-01-01T00:01:00Z' }]
  assert.deepEqual(findGpsSignalLoss(new Map([['Alice', threeGood]])), new Set())
})

test('findGpsSignalLoss resets the clear-streak if heading is lost again before it fully clears', () => {
  const base = { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762 }
  const positions = [
    { ...base, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
    { ...base, heading: null, timestamp: '2024-01-01T00:00:15Z' }, // lost
    { ...base, heading: 91, timestamp: '2024-01-01T00:00:30Z' }, // good (streak 1)
    { ...base, heading: 92, timestamp: '2024-01-01T00:00:45Z' }, // good (streak 2)
    // Heading lost again before streak reaches 3 - resets the streak, so it's still flagged.
    { ...base, heading: null, timestamp: '2024-01-01T00:01:00Z' },
  ]
  assert.deepEqual(findGpsSignalLoss(new Map([['Alice', positions]])), new Set(['Alice']))
})

test('findUltraConstrainedRunners flags a runner whose latest report at cutoff is ultra-constrained', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z', isUltraConstrained: false },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:00:15Z', isUltraConstrained: true },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:20Z').getTime()
  assert.deepEqual(findUltraConstrainedRunners(byRunner, cutoff), new Set(['Alice']))
})

test('findUltraConstrainedRunners clears immediately once a runner reports false again, unlike GPS signal loss', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z', isUltraConstrained: true },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:00:15Z', isUltraConstrained: false },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:20Z').getTime()
  assert.deepEqual(findUltraConstrainedRunners(byRunner, cutoff), new Set())
})

test('findUltraConstrainedRunners ignores a position after cutoff', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z', isUltraConstrained: false },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:00:30Z', isUltraConstrained: true },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:15Z').getTime()
  assert.deepEqual(findUltraConstrainedRunners(byRunner, cutoff), new Set())
})

test('findRunnersWithLowBattery flags "low" between the two thresholds', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z', batteryLevel: 30 },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:05Z').getTime()
  assert.deepEqual(findRunnersWithLowBattery(byRunner, cutoff), new Map([['Alice', 'low']]))
})

test('findRunnersWithLowBattery flags "critical" at or below the critical threshold, not "low"', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z', batteryLevel: 10 },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:05Z').getTime()
  assert.deepEqual(findRunnersWithLowBattery(byRunner, cutoff), new Map([['Alice', 'critical']]))
})

test('findRunnersWithLowBattery omits a runner above the low threshold', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z', batteryLevel: 31 },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:05Z').getTime()
  assert.deepEqual(findRunnersWithLowBattery(byRunner, cutoff), new Map())
})

test('findRunnersWithLowBattery omits a runner with no reported battery level, never assuming critical', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:05Z').getTime()
  assert.deepEqual(findRunnersWithLowBattery(byRunner, cutoff), new Map())
})

test('findRunnersWithLowBattery clears once a runner reports a recovered level again', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z', batteryLevel: 5 },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:00:15Z', batteryLevel: 80 },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:20Z').getTime()
  assert.deepEqual(findRunnersWithLowBattery(byRunner, cutoff), new Map())
})

test('positionsAtCutoff returns the last position at or before cutoff, omitting runners with none yet', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:00:10Z' },
    ]],
    ['Bob', [
      { runnerName: 'Bob', latitude: 2, longitude: 2, heading: null, timestamp: '2024-01-01T00:00:20Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:10Z').getTime()
  const result = positionsAtCutoff(byRunner, cutoff)
  assert.equal(result.length, 1)
  assert.equal(result[0][0].runnerName, 'Alice')
  assert.equal(result[0][0].timestamp, '2024-01-01T00:00:10Z')
})

test('findRunnersWithGap flags a runner with no position within the gap window at cutoff', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
      // Gap of 5 minutes before the next report — well past MISSING_GAP_MS.
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:05:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:02:00Z').getTime()
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set(['Alice']))
})

test('findRunnersWithGap does not flag a runner reporting normally at cutoff', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:00:15Z' },
      { runnerName: 'Alice', latitude: 2, longitude: 2, heading: null, timestamp: '2024-01-01T00:00:30Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:20Z').getTime()
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set())
})

test('findRunnersWithGap does not flag a runner who simply has not reported in yet', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:10:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:00Z').getTime()
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set())
})

test('findRunnersWithGap flags a runner who has stopped reporting, same as a mid-track gap', () => {
  // No later position exists to "prove" this is temporary rather than permanent — but during
  // forward playback of a recording there's essentially never a later position cached yet
  // regardless (see useSessionTimeline.ts's ensureCovered, which only fetches behind the
  // playhead), so this can't be required. A runner who stopped for good reads as missing
  // indefinitely, same as one who returns after a long gap — the marker just reflects "no
  // data right now" either way.
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:10:00Z').getTime()
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set(['Alice']))
})

test('findRunnersWithGap only flags runners actually affected, alongside unaffected ones', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:05:00Z' },
    ]],
    ['Bob', [
      { runnerName: 'Bob', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:01:45Z' },
      { runnerName: 'Bob', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:02:15Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:02:00Z').getTime()
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set(['Alice']))
})

test('findRunnersWithGap does not flag a satellite runner still within its own reported cadence', () => {
  // 90s satellite interval would exceed the fixed MISSING_GAP_MS (60s) fallback, but the runner
  // self-reported nextExpectedAt, so that governs instead.
  const byRunner = new Map([
    ['Alice', [
      {
        runnerName: 'Alice', latitude: 0, longitude: 0, heading: null,
        timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:01:30Z',
      },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:00Z').getTime() // before nextExpectedAt
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set())
})

test('findRunnersWithGap does not flag a runner within the grace period after its reported nextExpectedAt', () => {
  const byRunner = new Map([
    ['Alice', [
      {
        runnerName: 'Alice', latitude: 0, longitude: 0, heading: null,
        timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:01:30Z',
      },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:30Z').getTime() + GRACE_MS - 1
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set())
})

test('findRunnersWithGap flags a runner once past nextExpectedAt plus the grace period', () => {
  const byRunner = new Map([
    ['Alice', [
      {
        runnerName: 'Alice', latitude: 0, longitude: 0, heading: null,
        timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:01:30Z',
      },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:30Z').getTime() + GRACE_MS + 1
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set(['Alice']))
})

test('findRunnersWithGap falls back to MISSING_GAP_MS when nextExpectedAt is absent', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:00Z').getTime() + 61_000 // past the 60s fallback
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set(['Alice']))
})

test('findLastSeenMs reports the last position at or before cutoff for every runner with one', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:05:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:10:00Z').getTime()
  assert.deepEqual(findLastSeenMs(byRunner, cutoff), new Map([
    ['Alice', new Date('2024-01-01T00:05:00Z').getTime()],
  ]))
})

test('findLastSeenMs omits a runner with no position at or before cutoff', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:10:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:00Z').getTime()
  assert.deepEqual(findLastSeenMs(byRunner, cutoff), new Map())
})

test('findAdaptiveCountdowns omits a runner on normal cadence', () => {
  const byRunner = new Map([
    ['Alice', [
      {
        runnerName: 'Alice', latitude: 0, longitude: 0, heading: null,
        timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:00:15Z', // 15s == normal
      },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:05Z').getTime()
  assert.deepEqual(findAdaptiveCountdowns(byRunner, cutoff, NORMAL_INTERVAL_MS), new Map())
})

test('findAdaptiveCountdowns omits a runner with no nextExpectedAt', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:05Z').getTime()
  assert.deepEqual(findAdaptiveCountdowns(byRunner, cutoff, NORMAL_INTERVAL_MS), new Map())
})

test('findAdaptiveCountdowns counts down for a runner on a slower-than-normal cadence', () => {
  const byRunner = new Map([
    ['Alice', [
      {
        runnerName: 'Alice', latitude: 0, longitude: 0, heading: null,
        timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:01:30Z', // 90s satellite cadence
      },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:00Z').getTime() // 30s remaining
  const countdowns = findAdaptiveCountdowns(byRunner, cutoff, NORMAL_INTERVAL_MS)
  assert.deepEqual(countdowns.get('Alice'), { status: 'counting-down', remainingMs: 30_000, intervalMs: 90_000 })
})

test('findAdaptiveCountdowns reports due once nextExpectedAt passes but within the grace window', () => {
  const byRunner = new Map([
    ['Alice', [
      {
        runnerName: 'Alice', latitude: 0, longitude: 0, heading: null,
        timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:01:30Z',
      },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:30Z').getTime() + GRACE_MS - 1
  const countdowns = findAdaptiveCountdowns(byRunner, cutoff, NORMAL_INTERVAL_MS)
  assert.equal(countdowns.get('Alice')?.status, 'due')
})

test('findAdaptiveCountdowns reports overdue once past nextExpectedAt plus the grace window', () => {
  const byRunner = new Map([
    ['Alice', [
      {
        runnerName: 'Alice', latitude: 0, longitude: 0, heading: null,
        timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:01:30Z',
      },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:30Z').getTime() + GRACE_MS + 1
  const countdowns = findAdaptiveCountdowns(byRunner, cutoff, NORMAL_INTERVAL_MS)
  assert.equal(countdowns.get('Alice')?.status, 'overdue')
})

test('formatCountdownSeconds renders under a minute as plain seconds', () => {
  assert.equal(formatCountdownSeconds(42_000), '42s')
  assert.equal(formatCountdownSeconds(1_000), '1s')
})

test('formatCountdownSeconds rounds up to the next whole second', () => {
  assert.equal(formatCountdownSeconds(41_200), '42s')
})

test('formatCountdownSeconds clamps negative remaining time to 0s', () => {
  assert.equal(formatCountdownSeconds(-5_000), '0s')
})

test('formatCountdownSeconds switches to M:SS at the 90s threshold', () => {
  assert.equal(formatCountdownSeconds(89_000), '89s')
  assert.equal(formatCountdownSeconds(90_000), '1:30')
})

test('formatCountdownSeconds pads seconds under 10 with a leading zero in M:SS form', () => {
  assert.equal(formatCountdownSeconds(149_000), '2:29')
  assert.equal(formatCountdownSeconds(125_000), '2:05')
})

test('formatTimeOfDay renders hour:minute:second — exact format is locale-dependent', () => {
  // toLocaleTimeString's exact output depends on the runtime's default locale/timezone (12h vs
  // 24h, AM/PM), so this only pins the shape rather than an exact string.
  assert.match(formatTimeOfDay(new Date('2024-01-01T00:00:00Z').getTime()), /^\d{1,2}:\d{2}:\d{2}(\s?[AP]M)?$/)
})

test('formatShortTimeOfDay renders a compact 12-hour time with lowercase am/pm', () => {
  // Built with the local Date constructor (not a UTC ISO string) so the expected wall-clock
  // value matches regardless of which timezone the test happens to run in.
  assert.equal(formatShortTimeOfDay(new Date(2024, 0, 1, 8, 26).getTime()), '8:26am')
  assert.equal(formatShortTimeOfDay(new Date(2024, 0, 1, 13, 5).getTime()), '1:05pm')
  assert.equal(formatShortTimeOfDay(new Date(2024, 0, 1, 12, 0).getTime()), '12:00pm')
  assert.equal(formatShortTimeOfDay(new Date(2024, 0, 1, 0, 0).getTime()), '12:00am')
})

test('normalizeUpdate keeps a race number, and adds none when there is none', () => {
  const update = { runnerName: 'AB', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:00Z' }
  assert.equal(normalizeUpdate({ ...update, raceNumber: '214' }).raceNumber, '214')
  assert.equal('raceNumber' in normalizeUpdate({ ...update, raceNumber: null }), false)
})

test('normalizeUpdate carries nextExpectedAt through from camelCase and PascalCase payloads', () => {
  assert.equal(
    normalizeUpdate({
      runnerName: 'Alice', latitude: 0, longitude: 0, heading: null,
      timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:00:15Z',
    }).nextExpectedAt,
    '2024-01-01T00:00:15Z',
  )
  assert.equal(
    normalizeUpdate({
      RunnerName: 'Alice', Latitude: 0, Longitude: 0, Heading: null, Timestamp: '2024-01-01T00:00:00Z',
    }).nextExpectedAt,
    null,
  )
})

test('normalizeUpdate carries isUltraConstrained through from camelCase and PascalCase payloads, defaulting to false', () => {
  assert.equal(
    normalizeUpdate({
      runnerName: 'Alice', latitude: 0, longitude: 0, heading: null,
      timestamp: '2024-01-01T00:00:00Z', isUltraConstrained: true,
    }).isUltraConstrained,
    true,
  )
  assert.equal(
    normalizeUpdate({
      RunnerName: 'Alice', Latitude: 0, Longitude: 0, Heading: null, Timestamp: '2024-01-01T00:00:00Z',
      IsUltraConstrained: true,
    }).isUltraConstrained,
    true,
  )
  assert.equal(
    normalizeUpdate({
      RunnerName: 'Alice', Latitude: 0, Longitude: 0, Heading: null, Timestamp: '2024-01-01T00:00:00Z',
    }).isUltraConstrained,
    false,
  )
})

test('findSleepingRunners flags a runner whose recent reports show negligible movement', () => {
  const byRunner = new Map([
    ['Alice', [
      // ~1m of jitter around the same spot, all within the sleeping window.
      { runnerName: 'Alice', latitude: -41.28650, longitude: 174.77620, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: -41.28651, longitude: 174.77620, heading: 90, timestamp: '2024-01-01T00:00:30Z' },
      { runnerName: 'Alice', latitude: -41.28650, longitude: 174.77621, heading: 90, timestamp: '2024-01-01T00:01:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:00Z').getTime()
  assert.deepEqual(findSleepingRunners(byRunner, cutoff), new Set(['Alice']))
})

test('findSleepingRunners does not flag a runner making steady progress', () => {
  const byRunner = new Map([
    ['Alice', [
      // ~100m between each report — clearly moving.
      { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: -41.2856, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:00:30Z' },
      { runnerName: 'Alice', latitude: -41.2847, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:01:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:00Z').getTime()
  assert.deepEqual(findSleepingRunners(byRunner, cutoff), new Set())
})

test('findSleepingRunners does not flag a runner with too few recent reports to judge', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:00:00Z').getTime()
  assert.deepEqual(findSleepingRunners(byRunner, cutoff), new Set())
})

test('findSleepingRunners only judges movement within the recent window, ignoring older history', () => {
  const byRunner = new Map([
    ['Alice', [
      // Moved a lot long ago, but has been stationary for the last SLEEPING_WINDOW_MS.
      { runnerName: 'Alice', latitude: -41.30, longitude: 174.70, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
      { runnerName: 'Alice', latitude: -41.28650, longitude: 174.77620, heading: 90, timestamp: '2024-01-01T00:10:00Z' },
      { runnerName: 'Alice', latitude: -41.28651, longitude: 174.77620, heading: 90, timestamp: '2024-01-01T00:10:30Z' },
      { runnerName: 'Alice', latitude: -41.28650, longitude: 174.77621, heading: 90, timestamp: '2024-01-01T00:11:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:11:00Z').getTime()
  assert.deepEqual(findSleepingRunners(byRunner, cutoff), new Set(['Alice']))
})

test('findSleepingRunners is independent of a runner who is currently missing (no data to judge)', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:00:00Z' },
      // Big gap, then reappears — Alice is "missing" at the cutoff below, not "sleeping".
      { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:05:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:02:00Z').getTime()
  assert.deepEqual(findRunnersWithGap(byRunner, cutoff), new Set(['Alice']))
  // Only one position exists at/before cutoff, so there's nothing to compare it against.
  assert.deepEqual(findSleepingRunners(byRunner, cutoff), new Set())
})

test('findSleepingRunners widens its window to a satellite runner\'s own 90s cadence', () => {
  const byRunner = new Map([
    ['Alice', [
      // Satellite cadence: one report every 90s, nextExpectedAt 90s ahead each time.
      // Stationary throughout — only ~1m of jitter around the same spot.
      { runnerName: 'Alice', latitude: -41.28650, longitude: 174.77620, heading: 90, timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:01:30Z' },
      { runnerName: 'Alice', latitude: -41.28651, longitude: 174.77620, heading: 90, timestamp: '2024-01-01T00:01:30Z', nextExpectedAt: '2024-01-01T00:03:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:30Z').getTime()
  // A fixed 30s window would only ever see the latest report here (the previous one is 90s
  // back), so the "at least 2 reports" guard would never pass and Alice would never be flagged.
  assert.deepEqual(findSleepingRunners(byRunner, cutoff), new Set(['Alice']))
})

test('findSleepingRunners does not flag a satellite runner making steady progress between reports', () => {
  const byRunner = new Map([
    ['Alice', [
      // ~200m between each 90s report — clearly moving, despite the wider window.
      { runnerName: 'Alice', latitude: -41.2865, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:00:00Z', nextExpectedAt: '2024-01-01T00:01:30Z' },
      { runnerName: 'Alice', latitude: -41.2847, longitude: 174.7762, heading: 90, timestamp: '2024-01-01T00:01:30Z', nextExpectedAt: '2024-01-01T00:03:00Z' },
    ]],
  ])
  const cutoff = new Date('2024-01-01T00:01:30Z').getTime()
  assert.deepEqual(findSleepingRunners(byRunner, cutoff), new Set())
})

test('previousPositionBeforeMs is null when nobody has an earlier position', () => {
  assert.equal(previousPositionBeforeMs(new Map(), 0), null)
  const byRunner = new Map([
    ['Alice', [{ runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:10Z' }]],
  ])
  assert.equal(previousPositionBeforeMs(byRunner, new Date('2024-01-01T00:00:10Z').getTime()), null)
})

test('previousPositionBeforeMs is the latest strictly-earlier timestamp across all runners', () => {
  const byRunner = new Map([
    ['Alice', [
      { runnerName: 'Alice', latitude: 0, longitude: 0, heading: null, timestamp: '2024-01-01T00:00:10Z' },
      { runnerName: 'Alice', latitude: 1, longitude: 1, heading: null, timestamp: '2024-01-01T00:20:00Z' },
    ]],
    ['Bob', [
      { runnerName: 'Bob', latitude: 2, longitude: 2, heading: null, timestamp: '2024-01-01T00:05:00Z' },
    ]],
  ])
  const before = (iso: string) => previousPositionBeforeMs(byRunner, new Date(iso).getTime())
  assert.equal(before('2024-01-01T00:30:00Z'), new Date('2024-01-01T00:20:00Z').getTime())
  assert.equal(before('2024-01-01T00:20:00Z'), new Date('2024-01-01T00:05:00Z').getTime())
  assert.equal(before('2024-01-01T00:05:00Z'), new Date('2024-01-01T00:00:10Z').getTime())
})
